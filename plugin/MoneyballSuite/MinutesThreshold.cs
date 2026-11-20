using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Minuten-Schwelle, die mit dem Saisonfortschritt mitwächst: Der Guide setzt 2000 Minuten für eine
/// volle Saison voraus. Am Spieltag X gilt anteilig 2000 × Fortschritt, mindestens aber eine Untergrenze.
/// Das Spieldatum wird aus der Kopfleiste gelesen (Element #Month, z. B. "31.8.2026").
/// </summary>
internal static class MinutesThreshold
{
    public static double FullSeason = 2000;
    public static double Floor = 270;          // ~3 volle Spiele
    public static string Mode = "scaled";      // "scaled" oder "fixed"
    public static int StartMonth = 8, StartDay = 1;   // Saisonstart (europäischer Kalender)
    public static int EndMonth = 5, EndDay = 31;      // Saisonende

    static DateTime? _lastDate;
    static float _nextRead;

    public static void Configure(JsonElement root)
    {
        if (root.TryGetProperty("minMinutes", out var v)) FullSeason = v.GetDouble();
        if (!root.TryGetProperty("minutes", out var m)) return;
        if (m.TryGetProperty("mode", out var mode)) Mode = mode.GetString();
        if (m.TryGetProperty("floor", out var f)) Floor = f.GetDouble();
        if (m.TryGetProperty("seasonStart", out var s)) (StartMonth, StartDay) = ParseMonthDay(s.GetString());
        if (m.TryGetProperty("seasonEnd", out var e)) (EndMonth, EndDay) = ParseMonthDay(e.GetString());
    }

    static (int, int) ParseMonthDay(string mmdd)
    {
        var p = mmdd.Split('-');
        return (int.Parse(p[0]), int.Parse(p[1]));
    }

    /// <summary>Aktuelles Spieldatum aus der Kopfleiste (gecacht, alle 5 s neu gelesen).</summary>
    public static DateTime? GameDate()
    {
        if (Time.unscaledTime < _nextRead) return _lastDate;
        _nextRead = Time.unscaledTime + 5f;
        foreach (var root in UiDriver.Roots())
            foreach (var el in UiDriver.WalkPublic(root))
            {
                if (el.name != "Month") continue;
                var text = UiDriver.TextOfPublic(el);
                if (text != null && DateTime.TryParseExact(text, new[] { "d.M.yyyy", "dd.MM.yyyy", "M/d/yyyy", "d/M/yyyy" },
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    return _lastDate = d;
            }
        return _lastDate;
    }

    /// <summary>Anteil der laufenden Saison (0..1) zum Spieldatum.</summary>
    public static double SeasonProgress(DateTime date)
    {
        var startYear = (date.Month > StartMonth || (date.Month == StartMonth && date.Day >= StartDay)) ? date.Year : date.Year - 1;
        var start = new DateTime(startYear, StartMonth, StartDay);
        var end = new DateTime(startYear + (EndMonth < StartMonth ? 1 : 0), EndMonth, EndDay);
        var p = (date - start).TotalDays / (end - start).TotalDays;
        return Math.Clamp(p, 0, 1);
    }

    public static double Current()
    {
        if (Mode != "scaled") return FullSeason;
        var d = GameDate();
        if (d == null) return FullSeason;
        return Math.Max(Floor, Math.Round(FullSeason * SeasonProgress(d.Value) / 10) * 10);
    }

    public static string Describe()
    {
        var d = GameDate();
        if (Mode != "scaled") return $"Minuten-Schwelle fest: {FullSeason}";
        if (d == null) return $"Spieldatum nicht lesbar – Schwelle {FullSeason}";
        var p = SeasonProgress(d.Value);
        return $"Spieldatum {d:dd.MM.yyyy}, Saisonfortschritt {p:P0} → Minuten-Schwelle {Current()} (voll {FullSeason}, min. {Floor})";
    }
}
