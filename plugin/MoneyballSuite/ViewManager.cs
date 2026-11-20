using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SI.Bindable;

namespace MoneyballSuite;

/// <summary>
/// Verwaltet die eigene, wiederverwendete Ansicht "Moneyball" in FMs Ansichtssystem
/// (StreamedTableViewSettingsCollection), statt bei jedem Wechsel eine Kopie anzulegen.
/// </summary>
internal static class ViewManager
{
    public const string ViewName = "Moneyball";

    static StreamedTableViewSettingsCollection Collection(StreamedTable t) => t.m_streamedTableViewSettingsCollection;

    static IEnumerable<StreamedTableView> CustomViews(StreamedTableViewSettingsCollection c)
    {
        c.LoadCustomViews();
        var list = c.m_customViews;
        for (int i = 0; list != null && i < list.Count; i++) yield return list[i];
    }

    static string NameOf(StreamedTableView v) => v.SerialisedName ?? "";

    public static string List()
    {
        var t = TableLab.PlayerTable();
        var c = t == null ? null : Collection(t);
        if (c == null) return "Keine Tabelle/Ansichtssammlung sichtbar.";
        var sb = new StringBuilder();
        sb.AppendLine($"Sammlung '{c.name}', eigene Ansichten: {c.CustomViewCount}, Pfad-Beispiel: {c.CreateCustomViewFilePath("Beispiel")}");
        foreach (var v in CustomViews(c)) sb.AppendLine($"  '{NameOf(v)}' ({v.TableConfig?.Count ?? 0} Spalten)");
        var cur = t.m_streamedTableView;
        sb.Append($"Aktuell: '{(cur == null ? "-" : NameOf(cur))}' custom={cur?.IsCustomView}");
        return sb.ToString();
    }

    /// <summary>Löscht eigene Ansichten, deren Name mit dem Präfix beginnt (z. B. "Kopie von").</summary>
    public static string Delete(string prefix)
    {
        var t = TableLab.PlayerTable();
        var c = t == null ? null : Collection(t);
        if (c == null) return "Keine Ansichtssammlung.";
        var victims = CustomViews(c).Where(v => NameOf(v).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var v in victims) c.DeleteCustomView(v);
        c.InvalidateCustomViewCache();
        t.QueueViewDropdownRefresh();
        return $"{victims.Count} Ansicht(en) gelöscht: {string.Join(", ", victims.Select(NameOf))}";
    }

    /// <summary>Setzt die Spalten der Ansicht "Moneyball" (legt sie bei Bedarf einmalig an) und zeigt sie.</summary>
    public static string Apply(StreamedTable t, IList<string> columns)
    {
        var c = Collection(t);
        if (c == null) return "Tabelle hat keine Ansichtssammlung.";

        var configs = new Il2CppSystem.Collections.Generic.List<StreamedTableView.ColumnConfiguration>();
        foreach (var col in columns) configs.Add(new StreamedTableView.ColumnConfiguration(col, false));

        var view = CustomViews(c).FirstOrDefault(v => NameOf(v) == ViewName);
        bool created = false;
        if (view == null)
        {
            view = c.CreateCustomViewFromTableConfig(ViewName, configs);
            created = true;
        }
        else
        {
            view.CreateFromTableConfig(configs, true);
        }
        c.SaveCustomView(view);

        var ids = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var col in columns) ids.Add(col);

        // FM baut die Spalten nicht neu, wenn dasselbe Ansichtsobjekt schon aktiv ist → stufenweise erzwingen
        var steps = new List<string>();
        t.UpdateStreamedTableView(view);
        steps.Add("update");
        if (!t.BuiltColumnsMatch(ids))
        {
            t.ApplyViewColumns();
            steps.Add("apply");
        }
        if (!t.BuiltColumnsMatch(ids))
        {
            t.ReconfigureColumns(ids);
            t.Rebuild();
            steps.Add("reconfigure+rebuild");
        }
        var ok = t.BuiltColumnsMatch(ids);
        t.QueueViewDropdownRefresh();
        return $"Ansicht '{ViewName}' {(created ? "angelegt" : "aktualisiert")} ({columns.Count} Spalten; {string.Join("→", steps)}; passt={ok})";
    }
}
