using System;
using System.Linq;
using System.Text;

namespace MoneyballSuite;

/// <summary>
/// Diagnose: mehrere Spalten als Sortierebenen setzen und die von FM gestreamten
/// Sortierwerte (für ALLE Zeilen der Suche) auslesen.
/// </summary>
internal static class SortProbe
{
    public static string Set(string csvCols)
    {
        var t = TableLab.PlayerTable();
        if (t == null) return "Keine Tabelle.";
        var cols = csvCols.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sb = new StringBuilder();
        for (int i = 0; i < cols.Length; i++)
        {
            var e = t.EntryForColumn(cols[i]);
            if (e == null) { sb.AppendLine($"{cols[i]}: unbekannt"); continue; }
            t.SetSortingBinding(i, e.SortBinding.Path, false);
            sb.AppendLine($"Ebene {i}: {cols[i]} → {e.SortBinding.Path}");
        }
        t.ApplySorting();
        return sb.ToString().TrimEnd();
    }

    public static string Read(int n)
    {
        var t = TableLab.PlayerTable();
        if (t == null) return "Keine Tabelle.";
        var sd = t.m_sortData;
        int rows = sd._NumRows_k__BackingField, cols = sd._NumColumns_k__BackingField;
        var sb = new StringBuilder();
        sb.AppendLine($"SortData: rows={rows} cols={cols} receivedAll={t.ReceivedAllSortingData} isSorting={t.IsSorting} sortings={t.Sortings?.Count}");
        var received = string.Join(",", Enumerable.Range(0, cols).Select(c => sd.HasReceived(c) ? "1" : "0"));
        sb.AppendLine($"HasReceived je Spalte: {received}");
        var values = sd.Values;
        sb.AppendLine($"Values.Length={values?.Length}");
        if (values == null) return sb.ToString();
        var src = t.SourceData;
        for (int r = 0; r < Math.Min(n, rows); r++)
        {
            var parts = new string[cols];
            for (int c = 0; c < cols; c++)
            {
                var idx = r * cols + c;
                var v = idx < values.Length ? values[idx] : null;
                parts[c] = v == null ? "null" : $"{v.AsString()}({v.DataType?.Name})";
            }
            sb.AppendLine($"  row {r}: {string.Join(" | ", parts)}");
        }
        var ind = t.m_indices;
        if (ind != null)
            sb.AppendLine($"m_indices.Count={ind.Count}, erste: {string.Join(",", Enumerable.Range(0, Math.Min(8, ind.Count)).Select(i => ind[i]))}");
        return sb.ToString().TrimEnd();
    }
}
