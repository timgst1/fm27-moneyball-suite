using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MoneyballSuite;

/// <summary>
/// Liga-Stufen nach Kempis Guide: Elite (0), Pro (1), Semi-Pro (2 = alle übrigen Ligen).
/// Die Stufe legt fest, welche Ligen gescoutet werden – eine Pro-Mannschaft scoutet Elite- und Pro-Ligen,
/// Semi-Pro alle. Zuordnung über Vereinsland + Liganame aus data/leagues.json.
/// </summary>
internal static class LeagueTiers
{
    public const int Elite = 0, Pro = 1, Semi = 2;
    public static readonly string[] Names = { "Elite", "Pro", "Semi-Pro" };

    sealed record Rule(string Nation, Regex Division, int Tier);
    static readonly List<Rule> Rules = new();
    static readonly Dictionary<string, int> Cache = new();
    static bool _loaded;

    static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!, "leagues.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var (key, tier) in new[] { ("elite", Elite), ("pro", Pro) })
                foreach (var r in doc.RootElement.GetProperty(key).EnumerateArray())
                    Rules.Add(new Rule(r.GetProperty("nation").GetString(),
                        new Regex(r.GetProperty("division").GetString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), tier));
            Plugin.Logger.LogInfo($"Liga-Stufen geladen: {Rules.Count} Regeln.");
        }
        catch (Exception e) { Plugin.Logger.LogWarning("leagues.json: " + e.Message); }
    }

    /// <summary>Stufe einer Liga (0 Elite, 1 Pro, 2 Semi-Pro).</summary>
    public static int Of(string nation, string division)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(division)) return Semi;
        nation = (nation ?? "").Trim();
        division = division.Trim();
        var key = nation + "|" + division;
        if (Cache.TryGetValue(key, out var t)) return t;
        t = Semi;
        foreach (var r in Rules)
        {
            if (r.Nation != "*" && !string.Equals(r.Nation, nation, StringComparison.OrdinalIgnoreCase)) continue;
            if (!r.Division.IsMatch(division)) continue;
            t = Math.Min(t, r.Tier);
        }
        Cache[key] = t;
        return t;
    }

    /// <summary>Liegt eine Liga der Stufe t im Scouting-Raster der eigenen Stufe?</summary>
    public static bool InScope(int leagueTier) => leagueTier <= Settings.Tier;

    public static string Name(int t) => Names[Math.Clamp(t, 0, 2)];
}

/// <summary>Dauerhafte Plugin-Einstellungen (BepInEx/config/MoneyballSuite/settings.json).</summary>
internal static class Settings
{
    static readonly string FilePath = Path.Combine(CommandRunner.Dir, "settings.json");
    static bool _loaded;
    static int _tier = LeagueTiers.Semi;

    /// <summary>Eigene Stufe: welche Ligen gescoutet werden (Semi-Pro = alle).</summary>
    public static int Tier
    {
        get { Load(); return _tier; }
        set { _tier = Math.Clamp(value, 0, 2); Save(); }
    }

    static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
            if (doc.RootElement.TryGetProperty("tier", out var t)) _tier = Math.Clamp(t.GetInt32(), 0, 2);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("settings.json: " + e.Message); }
    }

    static void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(new { tier = _tier })); }
        catch (Exception e) { Plugin.Logger.LogWarning("settings.json speichern: " + e.Message); }
    }
}
