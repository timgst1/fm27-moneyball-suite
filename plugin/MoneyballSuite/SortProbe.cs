using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SI.Bindable;

namespace MoneyballSuite;

/// <summary>
/// Diagnose der Sortierdaten: Bei einer Sortierung werden Werte + Indexlisten abgegriffen und
/// gegen die angezeigten Zellwerte verglichen, um die Index-Zuordnung zu klären.
/// </summary>
internal static class SortProbe
{
    public static bool Armed;
    static string[] _values;
    static int[] _indBefore, _indAtCapture;
    static readonly List<string> HookLog = new();

    static int[] Snapshot(Il2CppSystem.Collections.Generic.List<int> l)
    {
        if (l == null) return Array.Empty<int>();
        var a = new int[l.Count];
        for (int i = 0; i < a.Length; i++) a[i] = l[i];
        return a;
    }

    public static string Start(string colId)
    {
        var t = TableLab.PlayerTable();
        if (t == null) return "Keine Tabelle.";
        _values = null;
        HookLog.Clear();
        _indBefore = Snapshot(t.m_indices);
        Armed = true;
        return "Probe scharf. " + RoleAmpel.SortBy(colId, RoleAmpel.SortDescendingFlag);
    }

    /// <summary>Aus dem ClearSortingState-Hook: letzte vollständige Datenlage merken.</summary>
    internal static void OnHook(StreamedListView list, string hook)
    {
        if (!Armed) return;
        var t = TableLab.PlayerTable();
        if (t == null || list.Pointer != t.Pointer) return;
        var sd = list.m_sortData;
        int rows = sd._NumRows_k__BackingField, cols = sd._NumColumns_k__BackingField;
        bool recv = cols > 0 && sd.HasReceived(0);
        HookLog.Add($"{hook}: rows={rows} recv={recv} receivedAll={list.ReceivedAllSortingData} isSorting={list.IsSorting}");
        if (rows <= 0 || cols <= 0 || !recv || sd.Values == null) return;
        var vals = new string[rows];
        int nonNull = 0;
        for (int r = 0; r < rows; r++)
        {
            var v = sd.Values[r * cols];
            vals[r] = v?.AsString();
            if (v != null) nonNull++;
        }
        HookLog.Add($"  → gespeichert, nonNull={nonNull}");
        _values = vals;
        _indAtCapture = Snapshot(list.m_indices);
    }

    public static string Compare(int n)
    {
        var t = TableLab.PlayerTable();
        if (t == null) return "Keine Tabelle.";
        Armed = false;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join("\n", HookLog.TakeLast(12)));
        if (_values == null) return sb.Append("Keine Werte gefangen.").ToString();
        var after = Snapshot(t.m_indices);
        sb.AppendLine($"Werte={_values.Length} indBefore={_indBefore.Length} indAtCapture={_indAtCapture.Length} indAfter={after.Length}");
        string V(int i) => i >= 0 && i < _values.Length ? _values[i] : "-";
        for (int v = 0; v < n && v < after.Length; v++)
        {
            sb.AppendLine($"view {v}: after={after[v]} → val[after]={V(after[v])} | val[v]={V(v)} | " +
                          $"capture={(v < _indAtCapture.Length ? _indAtCapture[v] : -1)} → val[capt]={V(v < _indAtCapture.Length ? _indAtCapture[v] : -1)} | " +
                          $"before={(v < _indBefore.Length ? _indBefore[v] : -1)}");
        }
        // Wo steht der Wert des obersten angezeigten Spielers in Values?
        return sb.ToString().TrimEnd();
    }
}

[HarmonyLib.HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.ClearSortingState))]
internal static class ProbeClearSortingStatePatch
{
    static void Prefix(StreamedListView __instance) => SortProbe.OnHook(__instance, "ClearSortingState");
}
