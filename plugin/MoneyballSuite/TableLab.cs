using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SI.Bindable;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Experimente mit FM27-Tabellen: Spaltendefinitionen (RowData) in TableTemplates
/// einschleusen und in sichtbare StreamedTables einfügen.
/// </summary>
internal static class TableLab
{
    static IEnumerable<TableTemplate> Templates()
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TableTemplate>()))
        {
            var t = o.TryCast<TableTemplate>();
            if (t != null) yield return t;
        }
    }

    public static StreamedTable Table(int no) => VisibleTables().ElementAtOrDefault(no);

    /// <summary>Die Spielerdatenbank-Tabelle (#playertable), sonst die größte sichtbare Tabelle.</summary>
    public static StreamedTable PlayerTable() =>
        VisibleTables().FirstOrDefault(t => t.name == "playertable")
        ?? VisibleTables().OrderByDescending(t => t.ItemCount).FirstOrDefault();

    static IEnumerable<StreamedTable> VisibleTables()
    {
        foreach (var root in UiDriver.Roots())
            foreach (var el in UiDriver.WalkPublic(root))
            {
                var t = el.TryCast<StreamedTable>();
                if (t != null && t.worldBound.width > 0) yield return t;
            }
    }

    public static string ListTemplates(string filter)
    {
        var sb = new StringBuilder();
        foreach (var t in Templates())
        {
            if (!string.IsNullOrEmpty(filter) && t.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var rows = t.m_rowData;
            sb.AppendLine($"{t.name}: {(rows == null ? 0 : rows.Length)} Spalten, lookup={(t.m_rowDataLookup == null ? "null" : t.m_rowDataLookup.Count.ToString())}");
        }
        return sb.Length == 0 ? "Keine TableTemplates geladen." : sb.ToString().TrimEnd();
    }

    /// <summary>Bau-/Sortierzustand der Spielertabelle (Diagnose, warum Spalten nicht neu gebaut werden).</summary>
    public static string TableState()
    {
        var t = PlayerTable();
        if (t == null) return "Keine Tabelle.";
        var sb = new StringBuilder();
        void Add(string name, Func<object> get)
        {
            try { sb.AppendLine($"{name} = {get()}"); }
            catch (Exception e) { sb.AppendLine($"{name} = <{e.GetType().Name}: {e.Message}>"); }
        }
        Add("IsSorting", () => t.IsSorting);
        Add("m_isSorting", () => t.m_isSorting);
        Add("m_isSortingFromBinding", () => t.m_isSortingFromBinding);
        Add("m_receivedSortingData", () => t.m_receivedSortingData);
        Add("Dirty", () => t.Dirty);
        Add("CanBuild", () => t.CanBuild());
        Add("m_stateChangeDepth", () => t.m_stateChangeDepth);
        Add("m_pendingDependencies", () => t.m_pendingDependencies);
        Add("m_waitingForInteraction", () => t.m_waitingForInteraction);
        Add("m_updateViewAfterBuild", () => t.m_updateViewAfterBuild);
        Add("m_pendingViewAction", () => t.m_pendingViewAction);
        Add("m_pendingConditionValidationCount", () => t.m_pendingConditionValidationCount);
        Add("m_pendingViewConditionCount", () => t.m_pendingViewConditionCount);
        Add("m_columnConditionsValidated", () => t.m_columnConditionsValidated);
        Add("m_viewConditionsValidated", () => t.m_viewConditionsValidated);
        Add("RequiresFullColumnRebuild", () => t.RequiresFullColumnRebuild());
        Add("m_indices.Count", () => t.m_indices?.Count);
        Add("SourceData.Count", () => t.SourceData?.Cast<Il2CppSystem.Collections.ICollection>().Count);
        Add("m_columnIDs", () =>
        {
            var ids = t.m_columnIDs; var l = new List<string>();
            if (ids != null) for (int i = 0; i < ids.Count; i++) l.Add(ids[i]);
            return string.Join(", ", l);
        });
        return sb.ToString();
    }

    public static string ListTables()
    {
        var sb = new StringBuilder();
        int i = 0;
        foreach (var t in VisibleTables())
        {
            var b = t.worldBound;
            sb.AppendLine($"[{i++}] #{t.name} items={t.ItemCount} rect=[{(int)b.x},{(int)b.y} {(int)b.width}x{(int)b.height}] sorted='{t.SortedColumn}'");
            var src = t.SourceData;
            if (src != null && src.Cast<Il2CppSystem.Collections.ICollection>().Count > 0)
            {
                var first = src[0];
                sb.AppendLine($"    SourceData[0] type={first?.GetIl2CppType()?.FullName} str='{first?.ToString()}'");
            }
        }
        return sb.Length == 0 ? "Keine sichtbare StreamedTable." : sb.ToString().TrimEnd();
    }

    /// <summary>Klont eine bestehende Spaltendefinition unter neuer ID in alle Templates, die sie kennen.</summary>
    public static string Inject(string fromId, string newId)
    {
        var sb = new StringBuilder();
        foreach (var t in Templates())
        {
            var lookup = t.m_rowDataLookup;
            if (lookup == null || !lookup.ContainsKey(fromId)) continue;
            if (lookup.ContainsKey(newId)) { sb.AppendLine($"{t.name}: '{newId}' existiert schon"); continue; }

            var src = lookup[fromId];
            var row = new TableTemplate.RowData();
            row.m_id = newId;
            row.m_headerLabelBinding = src.m_headerLabelBinding;
            row.m_hintLabelBinding = src.m_hintLabelBinding;
            row.m_translationID = src.m_translationID;
            row.m_translationArgs = src.m_translationArgs;
            row.m_hintID = src.m_hintID;
            row.m_hintArgs = src.m_hintArgs;
            row.m_sortBinding = src.m_sortBinding;
            row.m_sortBindingPlugin = src.m_sortBindingPlugin;
            row.m_sortAscending = src.m_sortAscending;
            row.m_defaultWidth = src.m_defaultWidth;
            row.m_minimumWidth = src.m_minimumWidth;
            row.m_allowWidthAutoResizing = src.m_allowWidthAutoResizing;
            row.m_autoSizeCellPadding = src.m_autoSizeCellPadding;
            row.m_cellClass = (src.m_cellClass ?? "") + " mb-cell";
            row.m_valueBindings = src.m_valueBindings;
            row.m_headerValueBindings = src.m_headerValueBindings;
            row.m_enableFooter = false;
            row.m_footerValueBindings = src.m_footerValueBindings;
            row.m_uxmlRef = src.m_uxmlRef;
            row.m_headerUxmlRef = src.m_headerUxmlRef;
            row.m_footerUxmlRef = src.m_footerUxmlRef;
            row.m_cellShortcuts = src.m_cellShortcuts;
            row._Uxml_k__BackingField = src._Uxml_k__BackingField;
            row._HeaderUxml_k__BackingField = src._HeaderUxml_k__BackingField;
            row._FooterUxml_k__BackingField = src._FooterUxml_k__BackingField;

            var old = t.m_rowData;
            var arr = new Il2CppReferenceArray<TableTemplate.RowData>(old.Length + 1);
            for (int i = 0; i < old.Length; i++) arr[i] = old[i];
            arr[old.Length] = row;
            t.m_rowData = arr;
            lookup[newId] = row;
            sb.AppendLine($"{t.name}: '{newId}' aus '{fromId}' eingefügt (jetzt {arr.Length})");
        }
        return sb.Length == 0 ? $"Kein Template kennt '{fromId}'." : sb.ToString().TrimEnd();
    }

    public static string AddColumn(string id, int index, int tableNo)
    {
        var tables = VisibleTables().ToList();
        if (tableNo >= tables.Count) return $"Tabelle {tableNo} nicht gefunden ({tables.Count} sichtbar).";
        var t = tables[tableNo];
        var entry = t.EntryForColumn(id);
        if (entry == null) return $"Tabelle kennt Spalte '{id}' nicht (Template nicht injiziert?).";
        t.AddColumn(id, index);
        return $"AddColumn('{id}', {index}) auf #{t.name}";
    }

    /// <summary>Texte aller Zellen einer Spaltenposition (erste n Zeilen).</summary>
    public static string Cells(int tableNo, int column, int n)
    {
        var tables = VisibleTables().ToList();
        if (tableNo >= tables.Count) return "Tabelle fehlt.";
        var t = tables[tableNo];
        var sb = new StringBuilder();
        var rows = UiDriver.WalkPublic(t).Where(e => e.ClassListContains("streamed-table-row") || e.name == "row").Take(n).ToList();
        sb.AppendLine($"Zeilen-Elemente gefunden: {rows.Count}");
        foreach (var row in rows)
        {
            var cell = StreamedTable.FindCellAtColumn(row, column);
            var texts = cell == null ? "<keine Zelle>" : string.Join(" | ", UiDriver.WalkPublic(cell).Select(UiDriver.TextOfPublic).Where(x => x != null));
            sb.AppendLine("  " + texts);
        }
        return sb.ToString().TrimEnd();
    }
}
