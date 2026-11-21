using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MoneyballSuite;

/// <summary>
/// "Vergleichsbasis erfassen": sortiert die Spielerdatenbank blockweise nach allen Kennzahlen und
/// speichert deren Verteilung (Spieler über der Minuten-Schwelle) für Perzentile. Dafür werden
/// temporäre Ansichten mit je ~7 Kennzahlen gezeigt; danach kommt die vorherige Rolle zurück.
/// </summary>
internal static class BasisRunner
{
    const int BatchSize = 7;
    static readonly Queue<RoleAmpel.Role> Batches = new();
    static RoleAmpel.Role _previous, _current;
    static int _total, _done;
    static float _startAfter;
    static bool _started;

    public static bool Running => _current != null || Batches.Count > 0;

    public static string Start()
    {
        if (Running) return "Vergleichsbasis läuft bereits.";
        if (TableLab.PlayerTable() == null || !RoleAmpel.IsSearchTable(TableLab.PlayerTable())) return "Vergleichsbasis nur in der Spielerdatenbank (Suche) erfassbar.";
        if (FitFilter.Running) return "Filter läuft gerade – bitte warten.";
        RoleAmpel.EnsureLoaded();
        _previous = RoleAmpel.Active;
        var metrics = MoneyballViews.Metric.Keys.Where(m => m != "Minuten").ToList();
        Batches.Clear();
        int k = 0;
        for (int i = 0; i < metrics.Count; i += BatchSize)
        {
            var chunk = metrics.Skip(i).Take(BatchSize).ToList();
            var role = new RoleAmpel.Role { Id = $"mb-basis-{++k}", Name = "Vergleichsbasis", Sort = chunk[0] };
            role.Criteria.Add(new RoleAmpel.Criterion { Metric = "Minuten", Op = ">=", Value = MinutesThreshold.Current() });
            foreach (var m in chunk) role.Criteria.Add(new RoleAmpel.Criterion { Metric = m, Op = ">=", Value = double.MinValue });
            Batches.Enqueue(role);
        }
        _total = Batches.Count;
        _done = 0;
        Next();
        return $"Vergleichsbasis gestartet: {metrics.Count} Kennzahlen in {_total} Blöcken.";
    }

    static void Next()
    {
        if (Batches.Count == 0) { Finish(); return; }
        _current = Batches.Dequeue();
        _current.Name = $"Vergleichsbasis {_done + 1}/{_total}";
        Plugin.Logger.LogInfo("[Basis] " + RoleAmpel.ActivateRole(_current, false).Split('\n')[0]);
        _started = false;
        _startAfter = Time.unscaledTime + 4f;
        FitFilter.Status = $"Vergleichsbasis {_done + 1}/{_total} …";
    }

    static void Finish()
    {
        _current = null;
        var msg = $"Vergleichsbasis fertig ({Basis.MetricCount} Kennzahlen)";
        Plugin.Logger.LogInfo("[Basis] " + msg);
        if (_previous != null) Plugin.Logger.LogInfo(RoleAmpel.ActivateRole(_previous, false).Split('\n')[0]);
        else RoleAmpel.Activate("aus");
        FitFilter.Status = msg;
    }

    public static void Tick()
    {
        if (_current == null) return;
        var t = TableLab.PlayerTable();
        if (t == null) { Plugin.Logger.LogWarning("[Basis] Tabelle weg – abgebrochen."); Batches.Clear(); _current = null; return; }
        if (!_started)
        {
            if (Time.unscaledTime < _startAfter || t.IsSorting || !RoleAmpel.ColumnsReady(t)) return;
            _started = true;
            Plugin.Logger.LogInfo("[Basis] " + FitFilter.Start(_current, 0, basisOnly: true));
            return;
        }
        if (FitFilter.Running) return;
        _done++;
        Next();
    }

    public static void Cancel() { Batches.Clear(); _current = null; }
}
