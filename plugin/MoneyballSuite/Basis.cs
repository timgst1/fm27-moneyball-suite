using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MoneyballSuite;

/// <summary>
/// Vergleichsbasis für Perzentile: Werteverteilung je Kennzahl über die Spieler der zuletzt
/// ausgewerteten Suche (nur Spieler über der Minuten-Schwelle). Wird von jedem Filterlauf und vom
/// Befehl "Vergleichsbasis erfassen" gefüllt und in BepInEx/config/MoneyballSuite/basis.json gespeichert.
/// </summary>
internal static class Basis
{
    static readonly string FilePath = Path.Combine(CommandRunner.Dir, "basis.json");
    static Dictionary<string, double[]> _sorted = new();
    static Dictionary<string, string> _stamp = new();
    static bool _loaded;

    /// <summary>Kennzahlen, bei denen weniger besser ist (aus den Rollenkriterien mit "&lt;=").</summary>
    static HashSet<string> LowerIsBetter =>
        _lower ??= RoleAmpel.All().SelectMany(r => r.Criteria).Where(c => c.Op == "<=").Select(c => c.Metric).ToHashSet();
    static HashSet<string> _lower;

    static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            var data = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath));
            foreach (var (k, e) in data!)
            {
                _sorted[k] = e.values;
                _stamp[k] = e.stamp;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("basis.json: " + e.Message); }
    }

    public sealed class Entry { public double[] values { get; set; } public string stamp { get; set; } }

    /// <summary>Verteilung einer Kennzahl übernehmen (values je Spieler, minutes je Spieler, gleiche Indizes).</summary>
    public static void Store(string metric, double[] values, double[] minutes, double minMinutes)
    {
        EnsureLoaded();
        var list = new List<double>(values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            if (double.IsNaN(values[i])) continue;
            if (minutes != null && (i >= minutes.Length || double.IsNaN(minutes[i]) || minutes[i] < minMinutes)) continue;
            list.Add(values[i]);
        }
        if (list.Count < 20) return; // zu wenig für sinnvolle Perzentile
        list.Sort();
        _sorted[metric] = list.ToArray();
        var date = MinutesThreshold.GameDate();
        _stamp[metric] = $"{list.Count} Spieler, Stand {(date == null ? "?" : date.Value.ToString("dd.MM.yyyy"))}";
    }

    public static void Save()
    {
        EnsureLoaded();
        try
        {
            var data = _sorted.ToDictionary(kv => kv.Key, kv => new Entry { values = kv.Value, stamp = _stamp.GetValueOrDefault(kv.Key) });
            File.WriteAllText(FilePath, JsonSerializer.Serialize(data));
        }
        catch (Exception e) { Plugin.Logger.LogWarning("basis.json speichern: " + e.Message); }
    }

    public static int MetricCount { get { EnsureLoaded(); return _sorted.Count; } }

    public static string Describe()
    {
        EnsureLoaded();
        if (_sorted.Count == 0) return "Keine Vergleichsbasis – Filter laufen lassen oder „Vergleichsbasis erfassen“.";
        var any = _stamp.Values.FirstOrDefault(s => s != null) ?? "";
        return $"Vergleichsbasis: {_sorted.Count} Kennzahlen ({any})";
    }

    /// <summary>Perzentil 0..100 (höher = besser), NaN wenn keine Basis.</summary>
    public static double Percentile(string metric, double v)
    {
        EnsureLoaded();
        if (double.IsNaN(v) || !_sorted.TryGetValue(metric, out var arr) || arr.Length == 0) return double.NaN;
        int lo = LowerBound(arr, v), hi = UpperBound(arr, v);
        var p = (lo + (hi - lo) / 2.0) / arr.Length * 100;
        return LowerIsBetter.Contains(metric) ? 100 - p : p;
    }

    static int LowerBound(double[] a, double v) { int l = 0, r = a.Length; while (l < r) { int m = (l + r) / 2; if (a[m] < v) l = m + 1; else r = m; } return l; }
    static int UpperBound(double[] a, double v) { int l = 0, r = a.Length; while (l < r) { int m = (l + r) / 2; if (a[m] <= v) l = m + 1; else r = m; } return l; }
}
