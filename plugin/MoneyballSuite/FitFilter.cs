using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SI.Bindable;
using UnityEngine;

namespace MoneyballSuite;

/// <summary>
/// Echter Moneyball-Filter über ALLE Spieler der aktuellen Suche (max. 10.000, FM-Limit):
/// FM streamt beim Sortieren die Sortierwerte aller Zeilen in StreamedListView.m_sortData und löscht
/// sie danach. Wir sortieren nacheinander nach jedem Rollenkriterium, greifen die Werte ab, berechnen
/// den Fit pro Spieler und kürzen am Ende die Anzeigeliste (m_indices) auf die Treffer.
/// </summary>
internal static class FitFilter
{
    enum Stage { Idle, NeedSort, WaitCapture, WaitString, NeedFinalSort, WaitFinal, Apply }

    static Stage _stage = Stage.Idle;
    static RoleAmpel.Role _role;
    static double _minFit;
    static readonly Queue<(RoleAmpel.Criterion crit, string colId)> Pending = new();
    static readonly Dictionary<RoleAmpel.Criterion, double[]> Data = new();
    static (RoleAmpel.Criterion crit, string colId) _current;
    static float _deadline;
    static double[] _captured;
    /// <summary>Kriterien ohne verwertbare Sortierdaten (z. B. alle Werte gleich) – zählen nicht zum Fit.</summary>
    static readonly List<RoleAmpel.Criterion> Skipped = new();
    public static string Status = "";

    // Liga-Erfassung: Sortierung der Spalte "Verein" kurzzeitig auf Liganame / Liga-Land umbiegen,
    // damit FM diese Texte für alle Spieler streamt (für die Liga-Stufe im Filter).
    // Spalten, deren Sortierung umgebogen wird (jede nur einmal pro Lauf – ein zweiter Klick kehrt nur die Richtung um)
    static readonly Queue<(string key, string path, string column)> StringJobs = new();
    static (string key, string path, string column) _currentString;
    static readonly Dictionary<string, string[]> StringData = new();
    static readonly List<string[]> StringCandidates = new();
    static readonly List<(TableTemplate.RowData row, BindingPath original)> SortOverrides = new();
    static bool _basisOnly;
    static bool _isSearch;
    /// <summary>Quellindizes der Treffer des letzten Filterlaufs.</summary>
    public static HashSet<int> MatchedSources = new();
    public static int LastMatches = -1;

    static StreamedTable Table => TableLab.PlayerTable();

    public static string Start(RoleAmpel.Role role, double minFit, bool basisOnly = false)
    {
        if (Table == null) return "Keine Spielertabelle.";
        RestoreSortBinding();
        _role = role;
        _minFit = minFit;
        _basisOnly = basisOnly;
        Pending.Clear();
        Data.Clear();
        Skipped.Clear();
        StringJobs.Clear();
        StringData.Clear();
        // Liga-Stufe nur in der Spielersuche – im eigenen Kader würde sie Spieler der eigenen Liga ausfiltern
        _isSearch = RoleAmpel.IsSearchTable(Table);
        if (!basisOnly && _isSearch && Settings.Tier < LeagueTiers.Semi)
        {
            StringJobs.Enqueue(("division", "binding.Club.Division.Name", "club-and-division"));
            StringJobs.Enqueue(("nation", "binding.Club.Nation.Name", "position"));
        }
        // Bereits sortierte Spalte nicht zuerst anfordern (Kopf-Klick würde nichts auslösen)
        var sorted = RoleAmpel.LastSortedCol;
        var list = role.Criteria.Select(c => (c, colId: MoneyballViews.Metric[c.Metric]))
            .OrderBy(x => x.colId == sorted ? 1 : 0).ToList();
        foreach (var x in list) Pending.Enqueue((x.c, x.colId));
        _stage = Stage.NeedSort;
        Status = $"Filter läuft: 0/{role.Criteria.Count}";
        return $"Filter gestartet für {role.Name} ({role.Criteria.Count} Kriterien, Fit ≥ {minFit:P0})";
    }

    public static bool Running => _stage != Stage.Idle;

    static List<int> _originalOrder;

    /// <summary>Reihenfolge vor dem Filtern wiederherstellen (Chip "Alle").</summary>
    public static void Restore()
    {
        var t = Table;
        if (t == null || _originalOrder == null) return;
        var ind = t.m_indices;
        if (ind.Count != _originalOrder.Count) { _originalOrder = null; return; }
        for (int i = 0; i < ind.Count; i++) ind[i] = _originalOrder[i];
        t.RefreshInternal();
        _originalOrder = null;
        LastMatches = -1;
        Status = "";
    }

    /// <summary>Nach Rollenwechsel: alte Reihenfolge ist ungültig.</summary>
    public static void ForgetOrder() { _originalOrder = null; LastMatches = -1; Status = ""; }

    /// <summary>Experiment: zwei Einträge der Anzeigeliste tauschen und Wirkung beobachten.</summary>
    public static string Swap(int a, int b, string refresh)
    {
        var t = Table;
        var ind = t.m_indices;
        var before = $"ind[{a}]={ind[a]} ind[{b}]={ind[b]}";
        (ind[a], ind[b]) = (ind[b], ind[a]);
        switch (refresh)
        {
            case "internal": t.RefreshInternal(); break;
            case "refresh": t.Refresh(); break;
            case "rebuild": t.Rebuild(); break;
            default: break;
        }
        return $"{before} → ind[{a}]={ind[a]} ind[{b}]={ind[b]} (refresh={refresh}); erste 6: {string.Join(",", Enumerable.Range(0, 6).Select(i => ind[i]))}";
    }

    /// <summary>Test: Anzeigeliste auf die Treffer kürzen (nach Apply).</summary>
    public static string Truncate()
    {
        var t = Table;
        if (t == null || LastMatches < 0) return "Kein Filterergebnis.";
        var ind = t.m_indices;
        if (ind.Count > LastMatches) ind.RemoveRange(LastMatches, ind.Count - LastMatches);
        t.RefreshInternal();
        return $"Gekürzt auf {ind.Count}; ItemCount={t.ItemCount}";
    }

    public static void Cancel() { if (_stage != Stage.Idle) Status = ""; _stage = Stage.Idle; RestoreSortBinding(); }

    static void OverrideSortBinding(string column, string path)
    {
        foreach (var o in UnityEngine.Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<TableTemplate>()))
        {
            var tt = o.TryCast<TableTemplate>();
            if (tt?.m_rowDataLookup == null || !tt.m_rowDataLookup.ContainsKey(column)) continue;
            var row = tt.m_rowDataLookup[column];
            if (!SortOverrides.Any(x => x.row.Pointer == row.Pointer)) SortOverrides.Add((row, row.m_sortBinding));
            row.m_sortBinding = new BindingPath(path);
        }
    }

    static void RestoreSortBinding()
    {
        foreach (var (row, original) in SortOverrides)
            try { row.m_sortBinding = original; } catch { }
        SortOverrides.Clear();
    }

    /// <summary>Diagnose: alle Ligen des letzten Filterlaufs mit Land, Anzahl und Stufe.</summary>
    public static string LeagueReport()
    {
        if (!StringData.TryGetValue("division", out var div) || !StringData.TryGetValue("nation", out var nat)) return "Keine Ligadaten (Filter mit Stufe Elite/Pro laufen lassen).";
        var groups = Enumerable.Range(0, Math.Min(div.Length, nat.Length))
            .Where(i => !string.IsNullOrEmpty(div[i]))
            .GroupBy(i => (nat[i], div[i]))
            .Select(g => (g.Key.Item1, g.Key.Item2, n: g.Count(), tier: LeagueTiers.Of(g.Key.Item1, g.Key.Item2)))
            .OrderBy(x => x.tier).ThenByDescending(x => x.n);
        return string.Join("\n", groups.Select(x => $"{LeagueTiers.Name(x.tier),-8} {x.n,5}  {x.Item1} | {x.Item2}"));
    }

    static readonly Dictionary<string, string> CleanCache = new();

    /// <summary>
    /// Sortierwert einer Link-Spalte → Klartext. FM liefert z. B. "AwAAAC…ZW4u" + "Deutschland": einen Base64-Block
    /// (Link-Daten mit Tooltip "Klicken, um Deutschland zu betrachten.") und dahinter den Namen. Die Grenze ist die
    /// kürzeste durch 4 teilbare Länge, deren Decodierung den Rest des Textes enthält.
    /// </summary>
    internal static string CleanLinkText(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.StartsWith("SI.Bindable")) return null;
        if (CleanCache.TryGetValue(raw, out var cached)) return cached;
        var original = raw;
        if (!_loggedRaw)
        {
            _loggedRaw = true;
            var tail = raw.Length > 40 ? raw[^40..] : raw;
            Plugin.Logger.LogInfo($"[FitFilter] Rohwert-Beispiel (Länge {raw.Length}), Ende: {string.Join(" ", tail.Select(ch => ((int)ch).ToString("X")))}");
        }
        // Unsichtbare Steuer-/Formatzeichen entfernen (stehen u. a. zwischen Block und Name)
        raw = new string(raw.Where(ch => !char.IsControl(ch) &&
            System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.Format).ToArray());
        string result = raw;
        // 1. Weg: Der Binärblock endet mit einem Text, vor dem seine Länge (Int32) steht → Blockende exakt bestimmen
        for (int len = 8; len < raw.Length; len += 4)
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(raw[..len]); }
            catch { continue; }
            bool found = false;
            for (int pos = bytes.Length - 5; pos >= Math.Max(0, bytes.Length - 400) && !found; pos--)
            {
                int n = BitConverter.ToInt32(bytes, pos);
                if (n <= 0 || pos + 4 + n != bytes.Length) continue;
                int printable = 0;
                for (int k = pos + 4; k < bytes.Length; k++) if (bytes[k] >= 0x20) printable++;
                found = printable >= 0.9 * n;
            }
            if (!found) continue;
            var rest = raw[len..].Trim();
            if (rest.Length > 0) { CleanCache[original] = rest; return rest; }
        }
        // 2. Weg (Rückfall): Grenze dort, wo der Rest im decodierten Tooltip vorkommt
        for (int len = 4; len < raw.Length; len += 4)
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(raw[..len]); }
            catch { continue; }
            var suffix = raw[len..].Trim();
            if (suffix.Length == 0) continue;
            var utf8 = System.Text.Encoding.UTF8.GetString(bytes);
            var utf16 = System.Text.Encoding.Unicode.GetString(bytes);
            if (utf8.Contains(suffix) || utf16.Contains(suffix)) { result = suffix; break; }
        }
        CleanCache[original] = result;
        return result;
    }
    static bool _loggedRaw;

    /// <summary>Wie gut passt eine Textreihe zur Anzeige-Reihenfolge (auf- oder absteigend)? 0..1</summary>
    static double StringScore(string[] arr, Il2CppSystem.Collections.Generic.List<int> ind)
    {
        // Leere Werte (Spieler ohne Verein) überspringen – sie stehen je nach Richtung gesammelt oben oder unten
        int asc = 0, desc = 0, cmp = 0;
        string prev = null;
        for (int i = 0; i < ind.Count && cmp < 3000; i++)
        {
            var r = ind[i];
            if (r < 0 || r >= arr.Length) continue;
            var b = arr[r];
            if (string.IsNullOrEmpty(b)) continue;
            if (prev != null)
            {
                cmp++;
                var c = string.Compare(prev, b, StringComparison.CurrentCultureIgnoreCase);
                if (c <= 0) asc++;
                if (c >= 0) desc++;
            }
            prev = b;
        }
        return cmp == 0 ? 0 : (double)Math.Max(asc, desc) / cmp;
    }

    /// <summary>Verteilungen der erfassten Kennzahlen als Vergleichsbasis speichern.</summary>
    static void StoreBasis()
    {
        // Vergleichsbasis nur aus der Spielersuche (Kader o. Ä. wären zu klein / verzerrt)
        if (!_isSearch) return;
        var minutes = Data.FirstOrDefault(kv => kv.Key.Metric == "Minuten").Value;
        var thr = MinutesThreshold.Current();
        foreach (var (crit, arr) in Data)
        {
            if (crit.Metric == "Minuten") continue;
            Basis.Store(crit.Metric, arr, minutes, thr);
        }
        Basis.Save();
    }

    /// <summary>Wird von Harmony aufgerufen, kurz bevor FM die Sortierdaten verwirft.</summary>
    internal static void OnSortDataAvailable(StreamedListView list, string hook)
    {
        if (_stage != Stage.WaitCapture && _stage != Stage.WaitFinal && _stage != Stage.WaitString) return;
        var t = Table;
        if (t == null || list.Pointer != t.Pointer) return;
        var sd = list.m_sortData;
        int rows = sd._NumRows_k__BackingField, cols = sd._NumColumns_k__BackingField;
        var values = sd.Values;
        // Nur vollständige Datensätze sammeln; welcher davon zur angeforderten Spalte gehört,
        // entscheidet Tick() anhand der neuen Anzeige-Reihenfolge (die Daten können eine Sortierung hinterherhängen).
        bool complete = rows > 0 && cols > 0 && values != null && sd.HasReceived(0) && list.ReceivedAllSortingData;
        if (!complete) return;
        if (_stage == Stage.WaitString)
        {
            var sarr = new string[rows];
            for (int r = 0; r < rows; r++) { var v = values[r * cols]; sarr[r] = v == null ? null : CleanLinkText(v.AsString()); }
            StringCandidates.Add(sarr);
            return;
        }
        var arr = new double[rows];
        for (int r = 0; r < rows; r++)
        {
            var v = values[r * cols];
            arr[r] = v == null ? double.NaN : ParseRaw(v.AsString());
        }
        Candidates.Add(arr);
    }

    /// <summary>Rohwerte der Sortierdaten: invariant ("3.5643", "1E-05"); sonst Anzeige-Parser.</summary>
    static double ParseRaw(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return double.NaN;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
        return RoleAmpel.Parse(s);
    }

    static readonly List<double[]> Candidates = new();
    static float _clickTime;

    /// <summary>Wie gut passt eine Datenreihe zur aktuellen (absteigenden) Anzeige-Reihenfolge? Anteil 0..1.</summary>
    static double SortedScore(double[] arr, Il2CppSystem.Collections.Generic.List<int> ind)
    {
        int n = Math.Min(400, ind.Count - 1), ok = 0, cmp = 0;
        for (int i = 0; i < n; i++)
        {
            double a = arr[ind[i]], b = arr[ind[i + 1]];
            if (double.IsNaN(a) || double.IsNaN(b)) continue;
            cmp++;
            if (a >= b - 1e-9) ok++;
        }
        return cmp == 0 ? 0 : (double)ok / cmp;
    }

    /// <summary>Kandidat wählen, der zur Sortierung passt UND sich vom vorigen Kriterium unterscheidet.</summary>
    static double[] PickCandidate(StreamedTable t)
    {
        var ind = t.m_indices;
        double[] best = null;
        foreach (var c in Candidates)
        {
            if (c.Length != ind.Count) continue;
            if (Data.Values.Any(d => ReferenceEquals(d, c) || d.SequenceEqual(c))) continue;
            var score = SortedScore(c, ind);
            if (score >= 0.98) best = c; // spätester passender gewinnt
        }
        return best;
    }


    public static void Tick()
    {
        if (_stage == Stage.Idle)
        {
            // Nach Abbruch/Fehler die umgebogene Sortierung der Vereinsspalte zurücksetzen
            if (SortOverrides.Count > 0) RestoreSortBinding();
            return;
        }
        var t = Table;
        if (t == null) { Cancel(); return; }

        switch (_stage)
        {
            case Stage.NeedSort:
                if (!RoleAmpel.ColumnsReady(t))
                {
                    Plugin.Logger.LogWarning("[FitFilter] Spalten der Rolle sind nicht aufgebaut – Abbruch.");
                    Status = "Filter fehlgeschlagen (Spalten nicht aufgebaut).";
                    _stage = Stage.Idle;
                    break;
                }
                if (Pending.Count == 0 && StringJobs.Count > 0)
                {
                    _currentString = StringJobs.Dequeue();
                    OverrideSortBinding(_currentString.column, _currentString.path);
                    StringCandidates.Clear();
                    _clickTime = Time.unscaledTime;
                    RoleAmpel.LastSortedCol = null; // gleiche Spalte erneut klicken
                    Plugin.Logger.LogInfo($"[FitFilter] Liga-Erfassung {_currentString.key}: " + RoleAmpel.HeaderSort(_currentString.column));
                    _deadline = Time.unscaledTime + 20f;
                    _stage = Stage.WaitString;
                    break;
                }
                if (Pending.Count == 0)
                {
                    RestoreSortBinding();
                    if (_basisOnly)
                    {
                        StoreBasis();
                        Status = $"Vergleichsbasis: {Data.Count} Kennzahlen erfasst";
                        Plugin.Logger.LogInfo("[FitFilter] " + Status);
                        _stage = Stage.Idle;
                        break;
                    }
                    _stage = Stage.NeedFinalSort;
                    break;
                }
                _current = Pending.Dequeue();
                _captured = null;
                Candidates.Clear();
                _clickTime = Time.unscaledTime;
                Plugin.Logger.LogInfo("[FitFilter] " + RoleAmpel.HeaderSort(_current.colId));
                _deadline = Time.unscaledTime + 20f;
                _stage = Stage.WaitCapture;
                break;

            case Stage.WaitCapture:
                // Sortierung fertig? Dann passenden Kandidaten suchen
                if (_captured == null && !t.IsSorting && Time.unscaledTime > _clickTime + 1.5f)
                {
                    _captured = PickCandidate(t);
                    if (_captured != null)
                    {
                        var ind = t.m_indices;
                        var top = string.Join(", ", Enumerable.Range(0, Math.Min(3, ind.Count)).Select(i => $"{ind[i]}={_captured[ind[i]]:0.###}"));
                        Plugin.Logger.LogInfo($"[FitFilter] erfasst {_current.colId} aus {Candidates.Count} Kandidaten: Top {top}");
                    }
                }
                if (_captured != null)
                {
                    if (IsConstant(_captured))
                    {
                        // FM liefert für manche Spalten keine echten Sortierwerte (alles gleich) → nicht bewertbar
                        Skipped.Add(_current.crit);
                        Plugin.Logger.LogWarning($"[FitFilter] {_current.colId}: Sortierwerte konstant – Kriterium wird übersprungen.");
                    }
                    else Data[_current.crit] = _captured;
                    Status = $"Filter läuft: {Data.Count + Skipped.Count}/{_role.Criteria.Count}";
                    _stage = Stage.NeedSort;
                }
                else if (Time.unscaledTime > _deadline)
                {
                    var dbg = string.Join("; ", Candidates.Select(c => $"len={c.Length} score={(c.Length == t.m_indices.Count ? SortedScore(c, t.m_indices) : -1):0.000}"));
                    Plugin.Logger.LogWarning($"[FitFilter] Keine Sortierdaten für {_current.colId} – Abbruch. SortedColumn='{t.SortedColumn}' isSorting={t.IsSorting} Kandidaten: {dbg}");
                    Status = "Filter fehlgeschlagen (keine Daten).";
                    _stage = Stage.Idle;
                }
                break;

            case Stage.WaitString:
                if (!t.IsSorting && Time.unscaledTime > _clickTime + 1.5f)
                {
                    var ind = t.m_indices;
                    string[] pick = null;
                    foreach (var c in StringCandidates)
                    {
                        if (c.Length != ind.Count) continue;
                        if (StringData.Values.Any(d => d.SequenceEqual(c))) continue;
                        if (StringScore(c, ind) >= 0.9) pick = c;
                    }
                    if (pick != null)
                    {
                        StringData[_currentString.key] = pick;
                        var common = pick.Where(x => !string.IsNullOrEmpty(x)).GroupBy(x => x).OrderByDescending(g => g.Count()).Take(4)
                            .Select(g => $"{g.Key} x{g.Count()}");
                        Plugin.Logger.LogInfo($"[FitFilter] Liga-Erfassung {_currentString.key}: {pick.Distinct().Count()} verschiedene, häufig: {string.Join(", ", common)}");
                        _stage = Stage.NeedSort;
                        break;
                    }
                }
                if (Time.unscaledTime > _deadline)
                {
                    // Ohne Ligadaten weiterfiltern statt abbrechen
                    var ind2 = t.m_indices;
                    var dbg = string.Join(" | ", StringCandidates.Select(c =>
                        $"len={c.Length} dup={StringData.Values.Any(d => d.SequenceEqual(c))} score={(c.Length == ind2.Count ? StringScore(c, ind2) : -1):0.000} " +
                        $"erste={string.Join("; ", Enumerable.Range(0, Math.Min(6, ind2.Count)).Select(i => ind2[i] < c.Length ? c[ind2[i]] ?? "null" : "?"))}"));
                    Plugin.Logger.LogWarning($"[FitFilter] Keine Ligadaten ({_currentString.key}, {StringCandidates.Count} Kandidaten) – Liga-Stufe wird nicht berücksichtigt. {dbg}");
                    StringJobs.Clear();
                    StringData.Clear();
                    _stage = Stage.NeedSort;
                }
                break;

            case Stage.NeedFinalSort:
                _clickTime = Time.unscaledTime;
                Plugin.Logger.LogInfo("[FitFilter] " + RoleAmpel.HeaderSort(MoneyballViews.Metric[_role.Sort]));
                _deadline = Time.unscaledTime + 20f;
                _stage = Stage.WaitFinal;
                break;

            case Stage.WaitFinal:
                // Fallback: falls kein Hook feuert, nach Ablauf der Sortierung trotzdem anwenden
                if (!t.IsSorting && Time.unscaledTime > _clickTime + 2f) _stage = Stage.Apply;
                else if (Time.unscaledTime > _deadline) _stage = Stage.Apply;
                break;

            case Stage.Apply:
                if (t.IsSorting) break; // warten, bis FM die sortierte Reihenfolge geschrieben hat
                Apply(t);
                _stage = Stage.Idle;
                break;
        }
    }

    static bool IsConstant(double[] a)
    {
        double? first = null;
        foreach (var v in a)
        {
            if (double.IsNaN(v)) continue;
            if (first == null) first = v;
            else if (Math.Abs(v - first.Value) > 1e-12) return false;
        }
        return true;
    }

    static void Apply(StreamedTable t)
    {
        var ind = t.m_indices;
        if (ind == null) { Status = "Filter: keine Indizes."; return; }
        int rows = Data.Values.Select(a => a.Length).DefaultIfEmpty(0).Min();
        StoreBasis();
        StringData.TryGetValue("division", out var divisions);
        StringData.TryGetValue("nation", out var nations);
        bool tierFilter = divisions != null && nations != null && divisions.Length >= rows && nations.Length >= rows;
        int outOfScope = 0;
        var tierCount = new int[3];
        var keep = new List<int>();
        for (int i = 0; i < ind.Count; i++)
        {
            int r = ind[i];
            if (r < 0 || r >= rows) continue;
            int pass = 0, total = 0;
            foreach (var (crit, arr) in Data)
            {
                total++;
                var v = arr[r];
                if (!double.IsNaN(v) && crit.Check(v)) pass++;
            }
            if (tierFilter)
            {
                var tier = LeagueTiers.Of(nations[r], divisions[r]);
                tierCount[tier]++;
                if (!LeagueTiers.InScope(tier)) { outOfScope++; continue; }
            }
            if (total > 0 && (double)pass / total + 1e-9 >= _minFit) keep.Add(r);
        }
        // Anzeige-Reihenfolge umordnen (gleiche Anzahl, keine Datenänderung): Treffer zuerst, Rest dahinter.
        // SourceData zu ersetzen bringt FM zum Absturz; Refresh() setzt m_indices zurück.
        var keepSet = new HashSet<int>(keep);
        _originalOrder = new List<int>(ind.Count);
        for (int i = 0; i < ind.Count; i++) _originalOrder.Add(ind[i]);
        var order = new List<int>(ind.Count);
        order.AddRange(keep);
        for (int i = 0; i < ind.Count; i++) if (!keepSet.Contains(ind[i])) order.Add(ind[i]);
        for (int i = 0; i < order.Count; i++) ind[i] = order[i];
        MatchedSources = keepSet;
        t.RefreshInternal();
        LastMatches = keep.Count;
        var skipNote = Skipped.Count == 0 ? "" : $", ohne {string.Join(", ", Skipped.Select(c => c.Metric))}";
        var tierNote = tierFilter ? $", Ligen bis {LeagueTiers.Name(Settings.Tier)}" : "";
        Status = $"{keep.Count} Treffer (Fit ≥ {_minFit:P0}{tierNote}{skipNote})";
        if (tierFilter)
            Plugin.Logger.LogInfo($"[FitFilter] Liga-Stufen der Suche: Elite {tierCount[0]}, Pro {tierCount[1]}, Semi-Pro {tierCount[2]}; außerhalb des Rasters: {outOfScope}");
        Plugin.Logger.LogInfo($"[FitFilter] {_role.Name}: {keep.Count} von {rows} Spielern erfüllen Fit ≥ {_minFit:P0}");
    }
}

[HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.ClearSortingState))]
internal static class ClearSortingStatePatch
{
    static void Prefix(StreamedListView __instance) => FitFilter.OnSortDataAvailable(__instance, "ClearSortingState");
}

[HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.StopSorting))]
internal static class StopSortingPatch
{
    static void Prefix(StreamedListView __instance) => FitFilter.OnSortDataAvailable(__instance, "StopSorting");
}

[HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.PostSortingDataChanged))]
internal static class PostSortingDataChangedPatch
{
    static void Postfix(StreamedListView __instance) => FitFilter.OnSortDataAvailable(__instance, "PostSortingDataChanged");
}
