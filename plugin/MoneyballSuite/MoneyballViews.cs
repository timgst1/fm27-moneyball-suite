using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SI.Bindable;

namespace MoneyballSuite;

/// <summary>
/// Moneyball-Datenansichten: pro Positionsgruppe die Kennzahlen, die in den Rollenfiltern
/// (Inspiration: "FM27 Moneyball Made Simple") verwendet werden – alles native FM-Spalten.
/// </summary>
internal static class MoneyballViews
{
    // Kurzname -> FM-Spalten-ID (PlayerTableFactory)
    public static readonly Dictionary<string, string> Metric = new()
    {
        ["Minuten"] = "stats-minutes",
        ["Saves%"] = "chalkboard-stats-save-ratio",
        ["xGP/90"] = "chalkboard-stats-expected-goals-prevented-per90",
        ["Fehler->Tor"] = "chalkboard-stats-mistakes-leading-to-goal",
        ["Pass%"] = "chalkboard-stats-pass-completion-ratio",
        ["Pässe/90"] = "chalkboard-stats-passes-attempted-per90",
        ["ProgPass/90"] = "chalkboard-stats-progressive-passes-per90",
        ["OP-KP/90"] = "chalkboard-stats-open-play-key-passes-per90",
        ["xA/90"] = "expected-assists-per90",
        ["Assists/90"] = "chalkboard-stats-assists-per90",
        ["Dribbl/90"] = "chalkboard-stats-dribbles-made-per90",
        ["Sprints/90"] = "chalkboard-stats-sprints-per90",
        ["Distanz/90"] = "chalkboard-stats-distance-covered-per90",
        ["OP-Flanken/90"] = "chalkboard-stats-open-play-crosses-attempted-per90",
        ["OP-Flanken%"] = "chalkboard-stats-open-play-crosses-completion-ratio",
        ["Flanken%"] = "chalkboard-stats-crosses-completion-ratio",
        ["BallGew/90"] = "chalkboard-stats-possession-won-per90",
        ["BallVerl/90"] = "chalkboard-stats-possession-lost-per90",
        ["Interc/90"] = "chalkboard-stats-interceptions-per90",
        ["Tackle%"] = "chalkboard-stats-tackle-completion-ratio",
        ["Blocks/90"] = "chalkboard-stats-shots-blocked-defending-per90",
        ["Klärungen/90"] = "chalkboard-stats-clearances-per90",
        ["Kopfball%"] = "chalkboard-stats-headers-won-ratio",
        ["xG/90"] = "expected-goals-per90",
        ["npxG/90"] = "non-penalty-expected-goals-per90",
        ["Tore/90"] = "stats-goals-per90",
        ["SoT/90"] = "chalkboard-stats-shots-on-target-per90",
        ["SoT%"] = "chalkboard-stats-shots-on-target-ratio",
        ["Conversion%"] = "chalkboard-stats-converstion-rate",
        ["Größe"] = "height",
    };

    // Kontext links: wer, wo, was kostet er
    static readonly string[] Identity =
    {
        "inf", "name", "age", "position", "club-and-division", "transfer-value", "wage", "contract-expiry-date", "stats-minutes",
    };

    public static readonly Dictionary<string, string[]> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tw"] = new[] { "Saves%", "xGP/90", "Fehler->Tor", "Pass%" },
        ["av"] = new[] { "OP-KP/90", "xA/90", "Dribbl/90", "Sprints/90", "OP-Flanken/90", "OP-Flanken%", "Flanken%",
                         "Interc/90", "BallGew/90", "BallVerl/90", "Tackle%", "Blocks/90", "Pass%" },
        ["iv"] = new[] { "Tackle%", "Interc/90", "Blocks/90", "Klärungen/90", "Kopfball%", "BallGew/90",
                         "ProgPass/90", "Pass%", "Dribbl/90", "OP-Flanken/90" },
        ["dm"] = new[] { "BallGew/90", "Interc/90", "Tackle%", "Blocks/90", "Klärungen/90", "BallVerl/90",
                         "Pass%", "Pässe/90", "ProgPass/90", "OP-KP/90", "xA/90", "xG/90", "Dribbl/90", "Sprints/90", "Distanz/90" },
        ["zm"] = new[] { "xG/90", "xA/90", "OP-KP/90", "ProgPass/90", "Dribbl/90", "SoT%", "Sprints/90", "Distanz/90",
                         "BallVerl/90", "Pass%" },
        ["fl"] = new[] { "xA/90", "Assists/90", "OP-KP/90", "Dribbl/90", "OP-Flanken/90", "Flanken%", "xG/90",
                         "Tore/90", "SoT%", "Sprints/90" },
        ["om"] = new[] { "xG/90", "npxG/90", "Tore/90", "xA/90", "Assists/90", "OP-KP/90", "Dribbl/90", "SoT/90", "SoT%", "Sprints/90" },
        ["st"] = new[] { "npxG/90", "xG/90", "Tore/90", "Conversion%", "SoT%", "SoT/90", "Kopfball%", "Größe",
                         "xA/90", "OP-KP/90", "ProgPass/90", "Pass%", "Dribbl/90", "Sprints/90" },
    };

    public static List<string> ColumnsFor(string group)
    {
        var cols = new List<string>(Identity);
        IEnumerable<string> metrics = group.Equals("alle", StringComparison.OrdinalIgnoreCase)
            ? Metric.Keys.Where(k => k != "Minuten")
            : Groups[group];
        foreach (var m in metrics)
        {
            var id = Metric[m];
            if (!cols.Contains(id)) cols.Add(id);
        }
        return cols;
    }

    public static string Apply(StreamedTable table, string group)
    {
        if (!group.Equals("alle", StringComparison.OrdinalIgnoreCase) && !Groups.ContainsKey(group))
            return $"Unbekannte Gruppe '{group}'. Verfügbar: alle, {string.Join(", ", Groups.Keys)}";

        var cols = ColumnsFor(group);
        var missing = cols.Where(c => table.EntryForColumn(c) == null).ToList();
        // Offizieller Weg (wie FMs "Ansicht anpassen"): eigene Ansicht aus Spaltenkonfigurationen erzeugen
        var configs = new Il2CppSystem.Collections.Generic.List<StreamedTableView.ColumnConfiguration>();
        var ids = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var c in cols.Except(missing))
        {
            configs.Add(new StreamedTableView.ColumnConfiguration(c, false));
            ids.Add(c);
        }
        table.CreateCustomView(configs, ids);

        var sb = new StringBuilder($"Ansicht '{group}': {ids.Count} Spalten gesetzt");
        if (missing.Count > 0) sb.Append($"; unbekannt: {string.Join(", ", missing)}");
        return sb.ToString();
    }
}
