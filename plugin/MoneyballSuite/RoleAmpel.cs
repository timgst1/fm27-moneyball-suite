using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SI.Bindable;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Rollen-Ampel: zeigt für eine gewählte Rolle die relevanten Kennzahlen in der Spielerdatenbank,
/// färbt jede Zelle nach dem Rollen-Schwellwert (grün = erfüllt, rot = verfehlt) und schreibt
/// "erfüllt/gesamt" in eine eigene Fit-Spalte. Liest die angezeigten Zellwerte aus – dadurch
/// unabhängig davon, wie FM die Daten intern streamt.
/// </summary>
internal static class RoleAmpel
{
    public const string FitColumn = "mb-fit";
    const string FitCloneFrom = "age-text";

    public sealed class Criterion
    {
        public string Metric;
        public string Op;
        public double Value;
        public bool Check(double v) => Op == "<=" ? v <= Value : v >= Value;
        public override string ToString() => $"{Metric} {Op} {Value.ToString(CultureInfo.InvariantCulture)}";
    }

    public sealed class Role
    {
        public string Id, Name, Sort;
        public List<Criterion> Criteria = new();
    }

    static readonly Dictionary<string, Role> Roles = new(StringComparer.OrdinalIgnoreCase);
    static double MinMinutes = 2000;

    public static Role Active;
    static List<string> ColumnOrder = new();
    static readonly HashSet<IntPtr> Painted = new();

    static readonly Color Pass = new(0.18f, 0.80f, 0.44f, 0.13f);
    static readonly Color Fail = new(0.94f, 0.39f, 0.38f, 0.11f);
    static readonly Color Unknown = new(1f, 1f, 1f, 0.03f);

    // ---------- Laden ----------

    public static string Load()
    {
        Roles.Clear();
        var path = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!, "roles.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        MinutesThreshold.Configure(root);
        MinMinutes = MinutesThreshold.FullSeason;
        foreach (var r in root.GetProperty("roles").EnumerateArray())
        {
            var role = new Role
            {
                Id = r.GetProperty("id").GetString(),
                Name = r.GetProperty("name").GetString(),
                Sort = r.GetProperty("sort").GetString(),
            };
            role.Criteria.Add(new Criterion { Metric = "Minuten", Op = ">=", Value = MinMinutes });
            foreach (var c in r.GetProperty("criteria").EnumerateArray())
                role.Criteria.Add(new Criterion
                {
                    Metric = c[0].GetString(),
                    Op = c[1].GetString(),
                    Value = c[2].GetDouble(),
                });
            Roles[role.Id] = role;
        }
        var unknown = Roles.Values.SelectMany(r => r.Criteria).Select(c => c.Metric)
            .Where(m => !MoneyballViews.Metric.ContainsKey(m)).Distinct().ToList();
        return $"{Roles.Count} Rollen geladen" + (unknown.Count > 0 ? $"; unbekannte Kennzahlen: {string.Join(", ", unknown)}" : "");
    }

    public static void EnsureLoaded() { if (Roles.Count == 0) Load(); }
    public static IEnumerable<Role> All() { EnsureLoaded(); return Roles.Values; }

    public static string List()
    {
        if (Roles.Count == 0) Load();
        return string.Join("\n", Roles.Values.Select(r => $"{r.Id,-8} {r.Name}  ({string.Join("; ", r.Criteria.Skip(1))})"));
    }

    // ---------- Rolle aktivieren ----------

    public static string Activate(string id)
    {
        if (Roles.Count == 0) Load();
        if (id is "aus" or "off" or "")
        {
            Active = null;
            ResetPaint();
            return "Rollen-Ampel aus.";
        }
        if (!Roles.TryGetValue(id, out var role)) return $"Unbekannte Rolle '{id}'. Liste: mbroles";
        return ActivateRole(role, true);
    }

    /// <summary>Rolle (auch eine temporäre, z. B. für die Vergleichsbasis) anzeigen. autoFilter: Fit-Filter danach starten.</summary>
    public static string ActivateRole(Role role, bool autoFilter)
    {
        var table = TableLab.PlayerTable();
        if (table == null) return "Keine Spielertabelle sichtbar.";

        EnsureFitColumn();
        var cols = new List<string> { "inf", "name", FitColumn, "age", "position", "club-and-division", "transfer-value", "wage", "contract-expiry-date" };
        // Sortierkennzahl zuerst, dann die Kriterien in Guide-Reihenfolge
        foreach (var m in new[] { role.Sort }.Concat(role.Criteria.Select(c => c.Metric)))
        {
            var colId = MoneyballViews.Metric[m];
            if (!cols.Contains(colId)) cols.Add(colId);
        }

        ColumnOrder = cols.Where(c => HasColumn(table, c)).ToList();
        var viewResult = ViewManager.Apply(table, ColumnOrder);
        ResetPaint();
        Active = role;
        role.Criteria[0].Value = MinutesThreshold.Current();
        // Sortieren erst im nächsten Tick – die Spalten werden gerade neu aufgebaut
        PendingSort = MoneyballViews.Metric[role.Sort];
        LastSortedCol = null;
        FitFilter.Cancel();
        FitFilter.ForgetOrder();
        PendingFilter = autoFilter && FitMin > 0;
        _readyRetries = 0;
        _readyRetryAt = Time.unscaledTime + 1.5f;
        return $"Rolle aktiv: {role.Name}\n{viewResult}\n{MinutesThreshold.Describe()}\nKriterien: {string.Join("; ", role.Criteria)}\nSortierung: {role.Sort} absteigend";
    }

    // ---------- Sortieren ----------

    static string PendingSort;
    public static bool SortDescendingFlag = false; // Bedeutung des bool-Parameters von SetSortingBinding (per Test ermittelt)

    /// <summary>Sortiert die Spielertabelle nach einer Spalte (über deren Sortier-Bindung, wie ein Klick auf den Kopf).</summary>
    public static string SortBy(string colId, bool flag)
    {
        var table = TableLab.PlayerTable();
        if (table == null) return "Keine Tabelle.";
        var entry = table.EntryForColumn(colId);
        if (entry == null) return $"Spalte '{colId}' unbekannt.";
        var path = entry.SortBinding.Path;
        switch (SortMode)
        {
            case "clear":
                table.ClearSortingBinding(0);
                table.SortedColumn = colId;
                table.SetSortingBinding(0, path, flag);
                table.ApplySorting();
                break;
            case "nosort":
                table.SetNoSorting();
                table.SortedColumn = colId;
                table.SetSortingBinding(0, path, flag);
                table.ApplySorting();
                break;
            case "header":
                // wie ein Klick auf den Spaltenkopf: persistierte Sortierdaten setzen, dann Spalten+Sortierung anwenden
                var idx = ColumnOrder.IndexOf(colId);
                table.UpdatePersistedColumnSortingData(Math.Max(0, idx), colId, flag);
                table.TrySetColumnsAndSort();
                break;
            case "update":
                table.SortedColumn = colId;
                table.SetSortingBinding(0, path, flag);
                table.UpdateSortingBinding();
                table.ApplySorting();
                break;
            default:
                table.SortedColumn = colId;
                table.SetSortingBinding(0, path, flag);
                table.ApplySorting();
                break;
        }
        return $"Sortiert nach {colId} ({path}), flag={flag}, mode={SortMode}";
    }

    public static string SortMode = "clear";

    /// <summary>Zuletzt per Kopf-Klick sortierte Spalte (FMs SortedColumn bleibt dabei leer).</summary>
    public static string LastSortedCol;

    /// <summary>
    /// Zuverlässiges Sortieren wie mit der Maus: Klick auf den Spaltenkopf der Spalte (Button).
    /// Ein Klick auf eine neue Spalte sortiert absteigend; ist die Spalte schon sortiert, wird nicht geklickt.
    /// </summary>
    public static string HeaderSort(string colId)
    {
        var table = TableLab.PlayerTable();
        if (table == null) return "Keine Tabelle.";
        if (LastSortedCol == colId) return $"Bereits sortiert nach {colId}.";
        var idx = ColumnOrder.IndexOf(colId);
        if (idx < 0) return $"Spalte {colId} nicht in der Ansicht.";
        var headers = UiDriver.WalkPublic(table)
            .Select(e => e.TryCast<TextElement>())
            .Where(t => t != null && t.ClassListContains("table-header-xs"))
            .ToList();
        // Kopf über der Zelle dieser Spalte finden (Position statt Reihenfolge – die Zählung ist versetzt)
        var row = Rows(table).FirstOrDefault();
        var cell = row == null ? null : Cell(row, idx);
        if (cell == null) return $"Keine Zelle für {colId}.";
        var cb = cell.worldBound;
        var header = headers
            .Where(h => h.worldBound.xMax > cb.xMin + 1 && h.worldBound.xMin < cb.xMax - 1)
            .OrderBy(h => Math.Abs(h.worldBound.xMin - cb.xMin))
            .FirstOrDefault();
        if (header == null) return $"Kein Kopf über Spalte {colId} (x={cb.xMin:0}).";
        for (VisualElement e = header; e != null; e = e.parent)
        {
            var btn = e.TryCast<Button>();
            if (btn?.clickable == null) continue;
            var evt = ClickEvent.GetPooled();
            evt.target = btn.Cast<IEventHandler>();
            btn.clickable.SimulateSingleClick(evt, 0);
            LastSortedCol = colId;
            return $"Kopf-Klick '{header.text}' → {colId}";
        }
        return $"Kein Button am Kopf '{header.text}'.";
    }

    // ---------- Fit-Hervorhebung ----------

    /// <summary>0 = alle normal; 0.75 = unter 75 % abdunkeln; 1 = nur volle Fits hell.</summary>
    public static double FitMin = 0;
    static readonly HashSet<IntPtr> DimmedRows = new();

    /// <summary>
    /// Fit-Stufe setzen. Bei > 0 läuft der echte Filter über alle Spieler der Suche (Treffer nach oben,
    /// Rest abgedunkelt dahinter); bei 0 wird die ursprüngliche Reihenfolge wiederhergestellt.
    /// </summary>
    public static string SetFitMin(double v)
    {
        FitMin = v;
        if (FitMin <= 0)
        {
            FitFilter.Cancel();
            FitFilter.Restore();
            return "Filter aus – alle Spieler in Rollen-Sortierung.";
        }
        if (Active == null) return $"Fit-Stufe {FitMin:P0} gesetzt (wirkt nach Rollenwahl).";
        var tbl = TableLab.PlayerTable();
        if (PendingSort != null || tbl == null || !ColumnsReady(tbl)) { PendingFilter = true; return "Filter startet, sobald die Spalten stehen und sortiert ist."; }
        return FitFilter.Start(Active, FitMin);
    }

    static bool PendingFilter;
    static float _filterAfter;
    static float _readyRetryAt;
    static int _readyRetries;

    /// <summary>Kennt die Tabelle diese Spalte? (EntryForColumn wirft bei unbekannten IDs)</summary>
    static bool HasColumn(StreamedTable table, string id)
    {
        try { return table.EntryForColumn(id) != null; }
        catch { return false; }
    }

    /// <summary>Ist die sichtbare Tabelle die Spielersuche (nicht Kader o. Ä.)?</summary>
    public static bool IsSearchTable(StreamedTable table)
    {
        try { return table?.m_streamedTableViewSettingsCollection?.name == "PlayerSearchResultsViewCollection"; }
        catch { return false; }
    }

    /// <summary>Hat die Tabelle die Spalten der aktiven Rolle gebaut?</summary>
    public static bool ColumnsReady(StreamedTable table) => ColumnOrder.Count > 0 && ViewManager.Built(table, ColumnOrder);

    static void EnsureFitColumn()
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<TableTemplate>()))
        {
            var t = o.TryCast<TableTemplate>();
            if (t?.m_rowDataLookup == null || !t.m_rowDataLookup.ContainsKey(FitCloneFrom)) continue;
            if (!t.m_rowDataLookup.ContainsKey(FitColumn)) TableLab.Inject(FitCloneFrom, FitColumn);
        }
    }

    // ---------- Zellen lesen ----------

    static readonly Regex Number = new(@"-?\d[\d.,]*");

    /// <summary>"0,22" / "43 %" / "12,0km" / "2.908" / "180 cm" → double. NaN wenn keine Zahl.</summary>
    public static double Parse(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return double.NaN;
        var m = Number.Match(s);
        if (!m.Success) return double.NaN;
        var t = m.Value;
        if (t.Contains(',') && t.Contains('.')) t = t.Replace(".", "").Replace(',', '.');
        else if (t.Contains(',')) t = t.Replace(',', '.');
        else if (Regex.IsMatch(t, @"^\d{1,3}(\.\d{3})+$")) t = t.Replace(".", "");
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
    }

    static string CellText(VisualElement cell)
    {
        if (cell == null) return null;
        var parts = UiDriver.WalkPublic(cell).Select(UiDriver.TextOfPublic).Where(x => x != null);
        return string.Join(" ", parts);
    }

    static List<VisualElement> Rows(StreamedTable table)
    {
        var rows = new List<VisualElement>();
        var seen = new HashSet<IntPtr>();
        foreach (var el in UiDriver.WalkPublic(table))
        {
            if (el.TryCast<TextElement>() == null) continue;
            var row = table.GetRowContaining(el);
            if (row == null || !seen.Add(row.Pointer)) continue;
            if (row.worldBound.height <= 0) continue;
            rows.Add(row);
        }
        return rows;
    }

    // Zellindex 0 ist die Auswahl-Checkbox; Spalte i der Ansicht liegt bei Zellindex i + 1.
    const int CellOffset = 1;
    static VisualElement Cell(VisualElement row, int columnIndex) => StreamedTable.FindCellAtColumn(row, columnIndex + CellOffset);
    static VisualElement RawCell(VisualElement row, int cellIndex) => StreamedTable.FindCellAtColumn(row, cellIndex);

    /// <summary>Diagnose: Spaltenindex → Zelltext für die ersten Zeilen.</summary>
    public static string RowDump(int n)
    {
        var table = TableLab.PlayerTable();
        if (table == null) return "Keine Tabelle.";
        var sb = new StringBuilder();
        var rows = Rows(table);
        sb.AppendLine($"Zeilen sichtbar: {rows.Count}; Spaltenreihenfolge: {string.Join(", ", ColumnOrder)}");
        foreach (var row in rows.Take(n))
        {
            var cells = new List<string>();
            for (int i = 0; i < Math.Max(ColumnOrder.Count, 12) + 2; i++)
                cells.Add($"{i}:{CellText(RawCell(row, i)) ?? "∅"}");
            sb.AppendLine(string.Join(" | ", cells));
        }
        return sb.ToString().TrimEnd();
    }

    // ---------- Malen ----------

    public static void Tick()
    {
        if (Active == null) return;
        var table = TableLab.PlayerTable();
        if (table == null) return;
        // Nur malen, solange unsere Ansicht aktiv ist – sonst passen die Spaltenindizes nicht
        var view = table.m_streamedTableView;
        if (view == null || view.SerialisedName != ViewManager.ViewName)
        {
            if (Painted.Count > 0) ResetPaint();
            return;
        }

        // Minuten-Kriterium wächst mit dem Spieldatum mit (Datum wird gecacht gelesen)
        Active.Criteria[0].Value = MinutesThreshold.Current();

        // Erst weitermachen, wenn FM die Spalten der Rolle wirklich gebaut hat – sonst treffen
        // Kopf-Klicks und Zellindizes die Spalten der vorherigen Rolle.
        if (!ColumnsReady(table))
        {
            if (Time.unscaledTime > _readyRetryAt && _readyRetries < 3)
            {
                _readyRetries++;
                _readyRetryAt = Time.unscaledTime + 2f;
                Plugin.Logger.LogInfo($"Spalten nicht aufgebaut – Versuch {_readyRetries}: " + ViewManager.Apply(table, ColumnOrder));
            }
            return;
        }

        if (PendingSort != null)
        {
            var col = PendingSort;
            PendingSort = null;
            try { Plugin.Logger.LogInfo(HeaderSort(col)); }
            catch (Exception e) { Plugin.Logger.LogWarning("Sortieren: " + e.Message); }
            _filterAfter = Time.unscaledTime + 3f;
        }
        if (PendingFilter && PendingSort == null && Time.unscaledTime > _filterAfter && !table.IsSorting && !FitFilter.Running)
        {
            PendingFilter = false;
            Plugin.Logger.LogInfo(FitFilter.Start(Active, FitMin));
        }

        int fitIndex = ColumnOrder.IndexOf(FitColumn);
        var metricIndex = Active.Criteria
            .Select(c => (c, idx: ColumnOrder.IndexOf(MoneyballViews.Metric[c.Metric])))
            .Where(x => x.idx >= 0).ToList();

        foreach (var row in Rows(table))
        {
            int pass = 0, total = 0;
            foreach (var (crit, idx) in metricIndex)
            {
                var cell = Cell(row, idx);
                if (cell == null) continue;
                var v = Parse(CellText(cell));
                total++;
                bool ok = !double.IsNaN(v) && crit.Check(v);
                if (ok) pass++;
                Paint(cell, double.IsNaN(v) ? Unknown : ok ? Pass : Fail);
            }
            if (fitIndex >= 0) WriteFit(Cell(row, fitIndex), pass, total);

            // Fit-Hervorhebung: Zeilen unter der Stufe abdunkeln (Zeilen werden recycelt → immer setzen)
            var ratio = total == 0 ? 0 : (double)pass / total;
            bool dim = FitMin > 0 && ratio + 1e-9 < FitMin;
            row.style.opacity = dim ? 0.28f : 1f;
            if (dim) DimmedRows.Add(row.Pointer);
        }
        LabelFitHeader(table);
    }

    static void Paint(VisualElement cell, Color c)
    {
        cell.style.backgroundColor = new StyleColor(c);
        Painted.Add(cell.Pointer);
    }

    static void WriteFit(VisualElement cell, int pass, int total)
    {
        if (cell == null) return;
        var labels = UiDriver.WalkPublic(cell).Select(e => e.TryCast<TextElement>()).Where(t => t != null).ToList();
        if (labels.Count == 0) return;
        var label = labels[0];
        // Vorlage "age-text" hat eine zweite Zeile ("Jahre alt") – ausblenden
        for (int i = 1; i < labels.Count; i++) labels[i].style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
        label.text = $"{pass}/{total}";
        var ratio = total == 0 ? 0 : (double)pass / total;
        label.style.color = new StyleColor(ratio >= 1 ? new Color(0.18f, 0.80f, 0.44f)
                                        : ratio >= 0.75 ? new Color(0.96f, 0.77f, 0.26f)
                                        : new Color(0.62f, 0.69f, 0.65f));
        label.style.unityFontStyleAndWeight = new StyleEnum<FontStyle>(FontStyle.Bold);
    }

    static void LabelFitHeader(StreamedTable table)
    {
        // Die Fit-Spalte erbt die Überschrift ihrer Vorlage ("Alter"); die erste Fundstelle links ist unsere.
        var headers = UiDriver.WalkPublic(table)
            .Select(e => e.TryCast<TextElement>())
            .Where(t => t != null && t.ClassListContains("table-header-xs"))
            .OrderBy(t => t.worldBound.x)
            .ToList();
        var fit = headers.FirstOrDefault(h => h.text == "Alter" || h.text == "Fit");
        if (fit != null && fit.text != "Fit") fit.text = "Fit";
    }

    static void ResetPaint()
    {
        var table = TableLab.PlayerTable();
        if (table == null) { Painted.Clear(); return; }
        foreach (var el in UiDriver.WalkPublic(table))
        {
            if (Painted.Contains(el.Pointer)) el.style.backgroundColor = new StyleColor(StyleKeyword.Null);
            if (DimmedRows.Contains(el.Pointer)) el.style.opacity = new StyleFloat(StyleKeyword.Null);
        }
        Painted.Clear();
        DimmedRows.Clear();
    }
}
