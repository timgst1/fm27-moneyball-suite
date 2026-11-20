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
    enum Stage { Idle, NeedSort, WaitCapture, NeedFinalSort, WaitFinal, Apply }

    static Stage _stage = Stage.Idle;
    static RoleAmpel.Role _role;
    static double _minFit;
    static readonly Queue<(RoleAmpel.Criterion crit, string colId)> Pending = new();
    static readonly Dictionary<RoleAmpel.Criterion, double[]> Data = new();
    static (RoleAmpel.Criterion crit, string colId) _current;
    static float _deadline;
    static double[] _captured;
    public static string Status = "";
    /// <summary>Quellindizes der Treffer des letzten Filterlaufs.</summary>
    public static HashSet<int> MatchedSources = new();
    public static int LastMatches = -1;

    static StreamedTable Table => TableLab.PlayerTable();

    public static string Start(RoleAmpel.Role role, double minFit)
    {
        if (Table == null) return "Keine Spielertabelle.";
        _role = role;
        _minFit = minFit;
        Pending.Clear();
        Data.Clear();
        foreach (var c in role.Criteria)
            Pending.Enqueue((c, MoneyballViews.Metric[c.Metric]));
        _stage = Stage.NeedSort;
        Status = $"Filter läuft: 0/{role.Criteria.Count}";
        return $"Filter gestartet für {role.Name} ({role.Criteria.Count} Kriterien, Fit ≥ {minFit:P0})";
    }

    public static bool Running => _stage != Stage.Idle;

    public static void Cancel() { _stage = Stage.Idle; Status = ""; }

    /// <summary>Wird von Harmony aufgerufen, kurz bevor FM die Sortierdaten verwirft.</summary>
    internal static void OnSortDataAvailable(StreamedListView list, string hook)
    {
        if (_stage != Stage.WaitCapture && _stage != Stage.WaitFinal) return;
        var t = Table;
        if (t == null || list.Pointer != t.Pointer) return;
        var sd = list.m_sortData;
        int rows = sd._NumRows_k__BackingField, cols = sd._NumColumns_k__BackingField;
        var values = sd.Values;
        Plugin.Logger.LogInfo($"[FitFilter] {hook}: rows={rows} cols={cols} recv0={(cols > 0 && sd.HasReceived(0))} stage={_stage}");
        if (rows <= 0 || cols <= 0 || values == null || !sd.HasReceived(0)) return;
        if (_stage == Stage.WaitFinal) { _stage = Stage.Apply; return; }

        var arr = new double[rows];
        for (int r = 0; r < rows; r++)
        {
            var v = values[r * cols];
            arr[r] = v == null ? double.NaN : RoleAmpel.Parse(v.AsString());
        }
        _captured = arr;
    }

    public static void Tick()
    {
        if (_stage == Stage.Idle) return;
        var t = Table;
        if (t == null) { Cancel(); return; }

        switch (_stage)
        {
            case Stage.NeedSort:
                if (Pending.Count == 0) { _stage = Stage.NeedFinalSort; break; }
                _current = Pending.Dequeue();
                _captured = null;
                RoleAmpel.SortBy(_current.colId, RoleAmpel.SortDescendingFlag);
                _deadline = Time.unscaledTime + 20f;
                _stage = Stage.WaitCapture;
                break;

            case Stage.WaitCapture:
                if (_captured != null)
                {
                    Data[_current.crit] = _captured;
                    Status = $"Filter läuft: {Data.Count}/{_role.Criteria.Count}";
                    _stage = Stage.NeedSort;
                }
                else if (Time.unscaledTime > _deadline)
                {
                    Plugin.Logger.LogWarning($"[FitFilter] Keine Sortierdaten für {_current.colId} – Abbruch.");
                    Status = "Filter fehlgeschlagen (keine Daten).";
                    _stage = Stage.Idle;
                }
                break;

            case Stage.NeedFinalSort:
                RoleAmpel.SortBy(MoneyballViews.Metric[_role.Sort], RoleAmpel.SortDescendingFlag);
                _deadline = Time.unscaledTime + 20f;
                _stage = Stage.WaitFinal;
                break;

            case Stage.WaitFinal:
                // Fallback: falls kein Hook feuert, nach Ablauf der Sortierung trotzdem anwenden
                if (!t.IsSorting && Time.unscaledTime > _deadline - 18f) _stage = Stage.Apply;
                else if (Time.unscaledTime > _deadline) _stage = Stage.Apply;
                break;

            case Stage.Apply:
                if (t.IsSorting) break; // warten, bis FM die sortierte Reihenfolge geschrieben hat
                Apply(t);
                _stage = Stage.Idle;
                break;
        }
    }

    static void Apply(StreamedTable t)
    {
        var ind = t.m_indices;
        if (ind == null) { Status = "Filter: keine Indizes."; return; }
        int rows = Data.Values.Select(a => a.Length).DefaultIfEmpty(0).Min();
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
            if (total > 0 && (double)pass / total + 1e-9 >= _minFit) keep.Add(r);
        }
        // Anzeige-Reihenfolge umordnen (gleiche Anzahl, keine Datenänderung): Treffer zuerst, Rest dahinter.
        // SourceData zu ersetzen bringt FM zum Absturz; Refresh() setzt m_indices zurück.
        var keepSet = new HashSet<int>(keep);
        var order = new List<int>(ind.Count);
        order.AddRange(keep);
        for (int i = 0; i < ind.Count; i++) if (!keepSet.Contains(ind[i])) order.Add(ind[i]);
        for (int i = 0; i < order.Count; i++) ind[i] = order[i];
        MatchedSources = keepSet;
        t.RefreshInternal();
        LastMatches = keep.Count;
        Status = $"{keep.Count} Treffer (Fit ≥ {_minFit:P0})";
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
