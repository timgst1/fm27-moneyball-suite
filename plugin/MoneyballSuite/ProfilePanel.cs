using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SI.Bindable;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Moneyball-Panel im Spielerprofil (Panel "PlayerReport"): ersetzt den Platz des Attribut-Radars
/// (umschaltbar). Die Kennzahlen kommen direkt aus FMs Binding-System: unsichtbare SIText-Elemente
/// binden "player.&lt;feld&gt;.propertyvalue" – dieselben Felder, die die Spalten der Spielerdatenbank nutzen.
/// Daraus werden die Fits für alle Rollen berechnet und die besten Rollen mit ihren Kriterien gezeigt.
/// </summary>
internal static class ProfilePanel
{
    const string HostName = "AttributeSpiderChartExpanded";
    const string PanelName = "mb-profile";
    static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    static VisualElement _host, _panel, _content;
    internal static VisualElement PanelElement => _panel;
    static readonly Dictionary<string, SIText> Probes = new();   // Kurzname → gebundenes Textelement
    static string _signature = "";
    internal static string _selectedRole;
    static bool _showRadar;

    public static void Tick()
    {
        var host = ProfileLab.FindByName(HostName);
        if (host == null || host.panel == null) { _host = null; ProfileOverlay.Close(); return; }
        if (_host == null || host.Pointer != _host.Pointer || _panel == null || _panel.panel == null)
        {
            Inject(host);
            return;
        }
        // Programmatisch eingefügte SIText binden nicht von selbst → anstoßen, solange noch keine Werte da sind
        if (Probes.Count > 0 && Probes.Values.All(p => string.IsNullOrEmpty(p.text)) && Time.unscaledTime > _bindAt)
        {
            foreach (var p in Probes.Values) { try { p.BindToData(); } catch { } }
            try { NameProbe?.BindToData(); } catch { }
            _bindAt = Time.unscaledTime + 2f;
        }
        Refresh(false);
    }

    static float _bindAt;

    // ---------- Aufbau ----------

    static void Inject(VisualElement host)
    {
        // Reste eines früheren Profils entfernen
        foreach (var old in UiDriver.WalkPublic(host).Where(e => e.name == PanelName).ToList()) old.RemoveFromHierarchy();
        _host = host;
        Probes.Clear();
        _signature = "";
        _selectedRole = null;

        _panel = new VisualElement { name = PanelName };
        _panel.AddToClassList("mb-profile");
        _panel.style.flexGrow = 1;
        _panel.style.alignSelf = Align.Stretch;

        // Unsichtbare Bindungs-Proben (eigener Container, nimmt keinen Platz ein)
        var probeBox = new VisualElement();
        probeBox.style.position = Position.Absolute;
        probeBox.style.width = 0;
        probeBox.style.height = 0;
        probeBox.style.overflow = Overflow.Hidden;
        probeBox.style.opacity = 0;
        foreach (var (metric, colId) in MoneyballViews.Metric)
        {
            var path = PlayerPath(colId);
            if (path == null) continue;
            var st = MakeProbe(path);
            probeBox.Add(st);
            Probes[metric] = st;
        }
        var nameProbe = MakeProbe("player.Name");
        probeBox.Add(nameProbe);
        NameProbe = nameProbe;
        _panel.Add(probeBox);

        _content = new VisualElement();
        _content.style.flexGrow = 1;
        _panel.Add(_content);

        host.Add(_panel);
        _bindAt = 0;
        ApplyMode();
        RenderWaiting();
        Plugin.Logger.LogInfo($"Moneyball-Profilpanel eingefügt ({Probes.Count} Kennzahlen gebunden).");
    }

    /// <summary>Wertbindung der Tabellenspalte ("binding.x.propertyvalue") auf den Profilspieler umschreiben.</summary>
    static string PlayerPath(string colId)
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<TableTemplate>()))
        {
            var t = o.TryCast<TableTemplate>();
            if (t?.m_rowDataLookup == null || !t.m_rowDataLookup.ContainsKey(colId)) continue;
            var vb = t.m_rowDataLookup[colId].ValueBindings;
            for (int i = 0; vb != null && i < vb.Count; i++)
            {
                if (vb[i].from != "binding") continue;
                var to = vb[i].to.Path;
                if (to != null && to.StartsWith("binding.")) return "player." + to["binding.".Length..];
            }
        }
        return null;
    }

    static SIText NameProbe;
    static readonly System.Text.RegularExpressions.Regex Tags = new("<[^>]+>");
    internal static string PlayerName => NameProbe == null ? "" : Tags.Replace(NameProbe.text ?? "", "").Trim();

    static SIText MakeProbe(string path)
    {
        var st = new SIText();
        var bm = new BindingMethod<SIText>();
        bm.m_kind = BindingMethodKind.Direct;
        var db = new DirectBinding();
        db.Path = new BindingPath(path);
        db.Nullable = true;
        bm.m_direct = db;
        st.TextBinding = bm;
        st.text = "";
        return st;
    }

    static void ApplyMode()
    {
        if (_host == null) return;
        for (int i = 0; i < _host.childCount; i++)
        {
            var c = _host[i];
            if (c.name == PanelName) continue;
            c.style.display = _showRadar ? new StyleEnum<DisplayStyle>(StyleKeyword.Null) : new StyleEnum<DisplayStyle>(DisplayStyle.None);
        }
        _content.style.display = _showRadar ? DisplayStyle.None : DisplayStyle.Flex;
        _panel.style.flexGrow = _showRadar ? 0 : 1;
        // Bei Radar-Ansicht bleibt nur der Umschalter sichtbar
        Refresh(true);
    }

    // ---------- Werte ----------

    internal static double Value(string metric)
    {
        if (!Probes.TryGetValue(metric, out var st)) return double.NaN;
        var s = st.text;
        if (string.IsNullOrWhiteSpace(s)) return double.NaN;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
    }

    internal sealed class RoleFit
    {
        public RoleAmpel.Role Role;
        public int Pass, Total;
        public double Ratio => Total == 0 ? 0 : (double)Pass / Total;
        public List<(RoleAmpel.Criterion c, double threshold, double value, bool? ok)> Rows = new();
    }

    internal static List<RoleFit> ComputeFits()
    {
        var minutes = MinutesThreshold.Current();
        var list = new List<RoleFit>();
        foreach (var role in RoleAmpel.All())
        {
            var f = new RoleFit { Role = role };
            for (int i = 0; i < role.Criteria.Count; i++)
            {
                var c = role.Criteria[i];
                var thr = i == 0 && c.Metric == "Minuten" ? minutes : c.Value;
                var v = Value(c.Metric);
                bool? ok = double.IsNaN(v) ? null : (c.Op == "<=" ? v <= thr : v >= thr);
                f.Rows.Add((c, thr, v, ok));
                f.Total++;
                if (ok == true) f.Pass++;
            }
            list.Add(f);
        }
        // Beste zuerst: Fit-Quote, dann Anzahl erfüllter Kriterien, dann Sortierkennzahl der Rolle
        return list.OrderByDescending(f => Math.Round(f.Ratio, 6))
                   .ThenByDescending(f => f.Pass)
                   .ThenByDescending(f => { var v = Value(f.Role.Sort); return double.IsNaN(v) ? double.MinValue : v; })
                   .ToList();
    }

    // ---------- Darstellung ----------

    static void Refresh(bool force)
    {
        if (_content == null) return;
        var sig = string.Join("|", Probes.Select(p => p.Value.text)) + "#" + _selectedRole + "#" + _showRadar + "#" + MinutesThreshold.Current();
        if (!force && sig == _signature) return;
        _signature = sig;
        if (Probes.Values.All(p => string.IsNullOrEmpty(p.text))) { RenderWaiting(); return; }
        Render();
    }

    // Kopf (Titel) oben, Umschalter in der Fußzeile unten rechts: oben rechts in der Kachel
    // fängt FM Mausklicks ab, unten kommen sie an.
    static VisualElement _headSlot, _footSlot;

    static void EnsureFrame()
    {
        if (_headSlot == null || _headSlot.parent == null || _headSlot.parent.Pointer != _panel.Pointer)
        {
            _headSlot = new VisualElement();
            _panel.Insert(1, _headSlot);
        }
        if (_footSlot == null || _footSlot.parent == null || _footSlot.parent.Pointer != _panel.Pointer)
        {
            _footSlot = new VisualElement();
            _footSlot.AddToClassList("mb-profile__foot");
            _panel.Add(_footSlot);
        }
        _headSlot.Clear();
        _headSlot.style.display = _showRadar ? DisplayStyle.None : DisplayStyle.Flex;
        var head = new VisualElement();
        head.AddToClassList("mb-profile__head");
        head.Add(RolePicker.MakeLabel("MONEYBALL", "thematic-md", "mb-profile__title"));
        _headSlot.Add(head);

        _footSlot.Clear();
        var all = RolePicker.MakeLabel("Alle Visualisierungen ›", "body-sm", "mb-profile__toggle", "mb-profile__toggle--accent");
        all.style.display = _showRadar ? DisplayStyle.None : DisplayStyle.Flex;
        RolePicker.Bind(all, ProfileOverlay.Open);
        _footSlot.Add(all);
        var toggle = RolePicker.MakeLabel(_showRadar ? "Moneyball zeigen ›" : "Radar zeigen ›", "body-sm", "mb-profile__toggle");
        RolePicker.Bind(toggle, () => { _showRadar = !_showRadar; ApplyMode(); });
        _footSlot.Add(toggle);
    }

    static void RenderWaiting()
    {
        EnsureFrame();
        _content.Clear();
        _content.Add(RolePicker.MakeLabel("Lade Statistiken …", "body-sm", "mb-profile__hint"));
    }

    static void Render()
    {
        EnsureFrame();
        _content.Clear();
        var fits = ComputeFits();
        if (fits.Count == 0) { _content.Add(RolePicker.MakeLabel("Keine Rollen geladen.", "body-sm", "mb-profile__hint")); return; }

        var minutes = Value("Minuten");
        var thr = MinutesThreshold.Current();
        _content.Add(RolePicker.MakeLabel(
            $"{(double.IsNaN(minutes) ? "–" : minutes.ToString("0", De))} Minuten · Schwelle {thr.ToString("0", De)} · per 90 laufende Saison",
            "body-sm", "mb-profile__hint"));

        var selected = fits.FirstOrDefault(f => f.Role.Id == _selectedRole) ?? fits[0];
        var cols = new VisualElement();
        cols.AddToClassList("mb-profile__cols");

        // Links: beste Rollen
        var top = fits.Take(8).ToList();
        if (!top.Contains(selected)) top.Add(selected);
        var list = new VisualElement();
        list.AddToClassList("mb-profile__col");
        list.Add(RolePicker.MakeLabel("BESTE ROLLEN", "body-sm-strong", "mb-profile__label"));
        foreach (var f in top)
        {
            var row = new VisualElement();
            row.AddToClassList("mb-prow");
            row.EnableInClassList("mb-prow--active", f == selected);
            row.Add(RolePicker.MakeLabel(f.Role.Name, "body-md", "mb-prow__name"));
            var bar = new VisualElement();
            bar.AddToClassList("mb-prow__bar");
            var fill = new VisualElement();
            fill.AddToClassList("mb-prow__fill");
            fill.AddToClassList(FitClass(f.Ratio));
            fill.style.width = new Length((float)(f.Ratio * 100), LengthUnit.Percent);
            bar.Add(fill);
            row.Add(bar);
            var fit = RolePicker.MakeLabel($"{f.Pass}/{f.Total}", "body-md-strong", "mb-prow__fit");
            fit.AddToClassList(FitClass(f.Ratio) + "-text");
            row.Add(fit);
            var id = f.Role.Id;
            RolePicker.Bind(row, () => { _selectedRole = id; Refresh(true); });
            list.Add(row);
        }
        cols.Add(list);

        // Rechts: Kriterien der gewählten Rolle
        var det = new VisualElement();
        det.AddToClassList("mb-profile__col");
        det.Add(RolePicker.MakeLabel($"KRITERIEN · {selected.Role.Name.ToUpperInvariant()}", "body-sm-strong", "mb-profile__label"));
        foreach (var (c, threshold, value, ok) in selected.Rows)
        {
            var row = new VisualElement();
            row.AddToClassList("mb-crit");
            row.Add(RolePicker.MakeLabel(c.Metric, "body-md", "mb-crit__name"));
            row.Add(RolePicker.MakeLabel(Format(c.Metric, value), "body-md-strong", "mb-crit__val"));
            row.Add(RolePicker.MakeLabel($"{(c.Op == "<=" ? "≤" : "≥")} {Format(c.Metric, threshold)}", "body-sm", "mb-crit__thr"));
            var mark = RolePicker.MakeLabel(ok == null ? "?" : ok.Value ? "✓" : "×", "body-md-strong", "mb-crit__mark");
            mark.AddToClassList(ok == null ? "mb-unknown-text" : ok.Value ? "mb-pass-text" : "mb-fail-text");
            row.Add(mark);
            det.Add(row);
        }
        cols.Add(det);
        _content.Add(cols);
    }

    internal static string FitClass(double ratio) => ratio >= 1 ? "mb-pass" : ratio >= 0.75 ? "mb-near" : "mb-low";

    internal static string Format(string metric, double v)
    {
        if (double.IsNaN(v)) return "–";
        if (metric.EndsWith("%")) return v.ToString("0", De) + " %";
        if (metric == "Minuten") return v.ToString("0", De);
        if (metric == "Größe") return v.ToString("0", De) + " cm";
        return v.ToString("0.00", De);
    }
}
