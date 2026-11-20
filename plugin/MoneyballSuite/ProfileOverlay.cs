using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Gesamtansicht "Alle Visualisierungen" für den Profilspieler (Overlay über dem Profil):
///  1. Rollen-Fit für alle Rollen, nach Positionsgruppen
///  2. Alle Kennzahlen mit Balken und den Rollen-Schwellen als Markierungen
///  3. Moneyball-Radar der gewählten Rolle (Wert relativ zur Schwelle je Kriterium) + Kriterienliste
/// Datenquelle sind die gebundenen Proben aus ProfilePanel.
/// </summary>
internal static class ProfileOverlay
{
    const string OverlayName = "mb-profile-overlay";
    static VisualElement _overlay;
    static readonly List<Delegate> KeepAlive = new();

    static readonly (string prefix, string title)[] Groups =
    {
        ("tw", "Torwart"), ("iv", "Innenverteidiger"), ("av", "Außenverteidiger"), ("wb", "Wingback"),
        ("dm", "Def. Mittelfeld"), ("zm", "Zentr. Mittelfeld"), ("fm", "Flügel (M)"), ("om", "Off. Mittelfeld"),
        ("fl", "Flügel (A)"), ("st", "Sturm"),
    };

    static readonly (string title, string[] metrics)[] MetricGroups =
    {
        ("Torgefahr", new[] { "xG/90", "npxG/90", "Tore/90", "SoT/90", "SoT%", "Conversion%" }),
        ("Kreation & Passspiel", new[] { "xA/90", "Assists/90", "OP-KP/90", "ProgPass/90", "Pässe/90", "Pass%", "OP-Flanken/90", "OP-Flanken%", "Flanken%" }),
        ("Ballführung & Physis", new[] { "Dribbl/90", "BallVerl/90", "Sprints/90", "Distanz/90", "Größe", "Minuten" }),
        ("Defensive", new[] { "BallGew/90", "Interc/90", "Tackle%", "Blocks/90", "Klärungen/90", "Kopfball%" }),
        ("Torwart", new[] { "Saves%", "xGP/90", "Fehler->Tor" }),
    };

    static Label L(string text, params string[] classes) => RolePicker.MakeLabel(text, classes);

    public static bool IsOpen => _overlay != null && _overlay.panel != null;

    // ---------- Hover-Tooltips für die Schwellen-Marken ----------
    // Kein Event-Callback über die IL2CPP-Brücke: Mausposition wird pro Frame geprüft (nur bei offener Ansicht).
    static readonly List<(VisualElement hit, VisualElement line, string text)> Hovers = new();
    static Label _tip;
    static VisualElement _hovered;

    static Vector2? MouseScreen()
    {
        try
        {
            var m = UnityEngine.InputSystem.Mouse.current;
            if (m != null) return m.position.ReadValue();
        }
        catch { }
        try { return (Vector2)UnityEngine.Input.mousePosition; } catch { return null; }
    }

    /// <summary>Jeden Frame aufrufen: Tooltip über der Marke unter dem Mauszeiger zeigen.</summary>
    public static void HoverTick()
    {
        if (!IsOpen || _tip == null || Hovers.Count == 0) return;
        var screen = MouseScreen();
        if (screen == null) return;
        var pos = RuntimePanelUtils.ScreenToPanel(_overlay.panel, new Vector2(screen.Value.x, Screen.height - screen.Value.y));
        VisualElement found = null;
        string text = null;
        VisualElement line = null;
        foreach (var (hit, l, t) in Hovers)
        {
            if (hit.panel == null || !hit.worldBound.Contains(pos)) continue;
            found = hit; text = t; line = l;
            break;
        }
        if (found == null)
        {
            if (_hovered != null) { SetHover(null, null); _tip.style.display = DisplayStyle.None; }
            return;
        }
        if (found != _hovered)
        {
            SetHover(found, line);
            _tip.text = text;
            _tip.style.display = DisplayStyle.Flex;
        }
        // Rechts unterhalb des Zeigers, am Fensterrand nach links/oben ausweichen
        var root = _overlay.worldBound;
        float x = pos.x + 16, y = pos.y + 16;
        var w = _tip.resolvedStyle.width; var h = _tip.resolvedStyle.height;
        if (!float.IsNaN(w) && x + w > root.xMax - 8) x = pos.x - w - 12;
        if (!float.IsNaN(h) && y + h > root.yMax - 8) y = pos.y - h - 12;
        _tip.style.left = x - root.x;
        _tip.style.top = y - root.y;
    }

    static VisualElement _hoverLine;
    static void SetHover(VisualElement hit, VisualElement line)
    {
        _hoverLine?.RemoveFromClassList("mb-ov__tick--hover");
        _hovered = hit;
        _hoverLine = line;
        _hoverLine?.AddToClassList("mb-ov__tick--hover");
    }

    /// <summary>Tooltip-Text: Schwelle, Rollen, die sie verlangen, und ob der Spieler sie erfüllt.</summary>
    static string TickText(string metric, double threshold, string op, double value)
    {
        var sym = op == "<=" ? "≤" : "≥";
        var head = $"{metric} {sym} {ProfilePanel.Format(metric, threshold)}";
        string roles;
        if (metric == "Minuten") roles = "Minuten-Schwelle aller Rollen (wächst mit dem Saisonfortschritt)";
        else
        {
            var names = RoleAmpel.All()
                .Where(r => r.Criteria.Any(c => c.Metric == metric && c.Op == op && Math.Abs(c.Value - threshold) < 1e-9))
                .Select(r => r.Name).ToList();
            roles = names.Count == 0 ? "–" : string.Join("\n", names.Select(n => "• " + n));
        }
        string verdict;
        if (double.IsNaN(value)) verdict = "Spielerwert unbekannt";
        else
        {
            var ok = op == "<=" ? value <= threshold : value >= threshold;
            verdict = $"{(ok ? "✓ erfüllt" : "× verfehlt")} – Spieler: {ProfilePanel.Format(metric, value)}";
        }
        return $"{head}\n{roles}\n{verdict}";
    }

    public static void Open()
    {
        Close();
        var anchor = ProfilePanel.PanelElement;
        var root = RolePicker.DocumentRoot(anchor);
        if (root == null) return;
        RoleAmpel.EnsureLoaded();

        var backdrop = new VisualElement { name = OverlayName };
        backdrop.AddToClassList("mb-backdrop");
        backdrop.style.position = Position.Absolute;
        backdrop.style.left = backdrop.style.top = 0;
        backdrop.style.right = backdrop.style.bottom = 0;
        backdrop.style.alignItems = Align.Center;
        backdrop.style.justifyContent = Justify.Center;
        RolePicker.Bind(backdrop, Close);

        var box = new VisualElement();
        box.AddToClassList("mb-role-popup");
        box.AddToClassList("mb-ov");
        // Klicks im Fenster nicht zum Hintergrund durchreichen
        RolePicker.Bind(box, () => { });
        Build(box);
        backdrop.Add(box);
        _tip = L("", "body-sm", "mb-tip");
        _tip.style.position = Position.Absolute;
        _tip.style.display = DisplayStyle.None;
        _tip.pickingMode = PickingMode.Ignore;
        backdrop.Add(_tip);
        _hovered = null;
        root.Add(backdrop);
        _overlay = backdrop;
    }

    public static void Close()
    {
        _overlay?.RemoveFromHierarchy();
        _overlay = null;
        _tip = null;
        _hovered = null;
        _hoverLine = null;
        Hovers.Clear();
    }

    static void Rebuild()
    {
        if (!IsOpen) return;
        var box = _overlay[0];
        box.Clear();
        Build(box);
    }

    static void Build(VisualElement box)
    {
        Hovers.Clear();
        _hovered = null;
        _hoverLine = null;
        var fits = ProfilePanel.ComputeFits();
        var selected = fits.FirstOrDefault(f => f.Role.Id == ProfilePanel._selectedRole) ?? fits.FirstOrDefault();

        // Kopf
        var head = new VisualElement();
        head.AddToClassList("mb-popup-head");
        var name = ProfilePanel.PlayerName;
        head.Add(L($"MONEYBALL – {(string.IsNullOrEmpty(name) ? "SPIELER" : name.ToUpperInvariant())}", "thematic-md", "mb-popup-title"));
        var close = L("Schließen ×", "body-md", "mb-popup-off");
        RolePicker.Bind(close, Close);
        head.Add(close);
        box.Add(head);
        var minutes = ProfilePanel.Value("Minuten");
        // Eine Kopfzeile: Minuten links, Liga (farbig) und Vergleichsbasis rechts
        var subRow = new VisualElement();
        subRow.AddToClassList("mb-popup-bar");
        subRow.AddToClassList("mb-ov__sub");
        subRow.Add(L($"{ProfilePanel.Format("Minuten", minutes)} Minuten · Schwelle {MinutesThreshold.Current():0} · per 90, laufende Saison · Klick auf eine Rolle zeigt ihr Radar",
            "body-sm", "mb-popup-hint"));
        var leagueLine = ProfilePanel.LeagueLine();
        var info = L($"{(leagueLine.Length > 0 ? leagueLine + "  ·  " : "")}{Basis.Describe()}", "body-sm", "mb-popup-hint");
        if (leagueLine.Length > 0) info.AddToClassList(ProfilePanel.League().inScope ? "mb-pass-text" : "mb-fail-text");
        subRow.Add(info);
        box.Add(subRow);

        // Links: Rollen oben, Kennzahlen darunter; rechts: Radar. Scrollt, falls der Bildschirm zu niedrig ist.
        var scroll = new ScrollView(ScrollViewMode.Vertical);
        scroll.AddToClassList("mb-ov__scroll");
        var cols = new VisualElement();
        cols.AddToClassList("mb-ov__cols");
        var left = new VisualElement();
        left.AddToClassList("mb-ov__left");
        left.Add(RolesSection(fits, selected));
        left.Add(MetricsSection());
        cols.Add(left);
        var right = new VisualElement();
        right.AddToClassList("mb-ov__radarsec");
        right.Add(ValueSection(fits));
        right.Add(RadarSection(selected));
        cols.Add(right);
        scroll.Add(cols);
        box.Add(scroll);

        // Schließen auch unten (unten kommen Klicks sicher an)
        var foot = new VisualElement();
        foot.AddToClassList("mb-profile__foot");
        var close2 = L("Schließen ×", "body-sm", "mb-profile__toggle");
        RolePicker.Bind(close2, Close);
        foot.Add(close2);
        box.Add(foot);
    }

    // ---------- 1. Rollen ----------

    static VisualElement RolesSection(List<ProfilePanel.RoleFit> fits, ProfilePanel.RoleFit selected)
    {
        var sec = Section("ROLLEN-FIT · ALLE ROLLEN", "mb-ov__roles");
        var grid = new VisualElement();
        grid.AddToClassList("mb-ov__rolegrid");
        var byId = fits.ToDictionary(f => f.Role.Id);
        foreach (var (prefix, title) in Groups)
        {
            var group = fits.Where(f => f.Role.Id.StartsWith(prefix + "-")).ToList();
            if (group.Count == 0) continue;
            var g = new VisualElement();
            g.AddToClassList("mb-ov__group");
            g.Add(L(title.ToUpperInvariant(), "body-sm-strong", "mb-group-title"));
            foreach (var f in group)
            {
                var row = new VisualElement();
                row.AddToClassList("mb-prow");
                row.AddToClassList("mb-ov__role");
                row.EnableInClassList("mb-prow--active", f == selected);
                var shortName = f.Role.Name.Contains("–") ? f.Role.Name[(f.Role.Name.IndexOf('–') + 1)..].Trim() : f.Role.Name;
                row.Add(L(shortName, "body-sm", "mb-prow__name"));
                row.Add(Bar(f.Ratio, ProfilePanel.FitClass(f.Ratio), "mb-ov__minibar"));
                var fit = L($"{f.Pass}/{f.Total}", "body-sm-strong", "mb-prow__fit");
                fit.AddToClassList(ProfilePanel.FitClass(f.Ratio) + "-text");
                row.Add(fit);
                var id = f.Role.Id;
                RolePicker.Bind(row, () => { ProfilePanel._selectedRole = id; Rebuild(); });
                g.Add(row);
            }
            grid.Add(g);
        }
        sec.Add(grid);
        return sec;
    }

    // ---------- 2. Kennzahlen ----------

    static VisualElement MetricsSection()
    {
        var sec = Section("ALLE KENNZAHLEN · MARKEN = ROLLEN-SCHWELLEN", "mb-ov__metrics");
        // Schwellen je Kennzahl über alle Rollen sammeln
        var thresholds = new Dictionary<string, List<(double v, string op)>>();
        foreach (var r in RoleAmpel.All())
            foreach (var c in r.Criteria.Skip(1))
            {
                if (!thresholds.TryGetValue(c.Metric, out var l)) thresholds[c.Metric] = l = new();
                if (!l.Any(x => Math.Abs(x.v - c.Value) < 1e-9 && x.op == c.Op)) l.Add((c.Value, c.Op));
            }
        thresholds["Minuten"] = new() { (MinutesThreshold.Current(), ">=") };

        var mcols = new VisualElement();
        mcols.AddToClassList("mb-ov__mcols");
        var colA = new VisualElement();
        colA.AddToClassList("mb-ov__mcol");
        var colB = new VisualElement();
        colB.AddToClassList("mb-ov__mcol");
        var colC = new VisualElement();
        colC.AddToClassList("mb-ov__mcol");
        mcols.Add(colA);
        mcols.Add(colB);
        mcols.Add(colC);
        sec.Add(mcols);
        // Spaltenzuordnung: Torgefahr + Torwart | Kreation | Ballführung + Defensive
        var columnOf = new Dictionary<string, VisualElement>
        {
            ["Torgefahr"] = colA, ["Torwart"] = colA, ["Kreation & Passspiel"] = colB,
            ["Ballführung & Physis"] = colC, ["Defensive"] = colC,
        };
        foreach (var (title, metrics) in MetricGroups.OrderBy(g => g.title == "Torwart" ? 1 : 0))
        {
            var target = columnOf[title];
            target.Add(L(title.ToUpperInvariant(), "body-sm-strong", "mb-group-title", "mb-ov__mgroup"));
            foreach (var m in metrics)
            {
                var v = ProfilePanel.Value(m);
                thresholds.TryGetValue(m, out var ths);
                ths ??= new();
                var maxT = ths.Count == 0 ? 0 : ths.Max(t => t.v);
                var scale = Math.Max(maxT * 1.5, double.IsNaN(v) ? 0 : v * 1.1);
                if (m.EndsWith("%")) scale = 100;
                if (scale <= 0) scale = 1;

                // Erfüllt der Spieler die strengste Schwelle / irgendeine / keine?
                string cls = "mb-low";
                if (!double.IsNaN(v) && ths.Count > 0)
                {
                    int met = ths.Count(t => t.op == "<=" ? v <= t.v : v >= t.v);
                    cls = met == ths.Count ? "mb-pass" : met > 0 ? "mb-near" : "mb-low";
                }

                var row = new VisualElement();
                row.AddToClassList("mb-ov__mrow");
                row.Add(L(m, "body-sm", "mb-crit__name"));
                row.Add(L(ProfilePanel.Format(m, v), "body-sm-strong", "mb-crit__val"));
                row.Add(PctLabel(m, v));
                var bar = new VisualElement();
                bar.AddToClassList("mb-ov__mbar");
                var fill = new VisualElement();
                fill.AddToClassList("mb-prow__fill");
                fill.AddToClassList(cls);
                fill.style.width = new Length((float)Math.Clamp(double.IsNaN(v) ? 0 : v / scale * 100, 0, 100), LengthUnit.Percent);
                bar.Add(fill);
                foreach (var (t, op) in ths)
                {
                    // Unsichtbare, breitere Trefferfläche mit der sichtbaren 2-px-Marke in der Mitte
                    var hit = new VisualElement();
                    hit.AddToClassList("mb-ov__tickhit");
                    hit.style.position = Position.Absolute;
                    hit.style.left = new Length((float)Math.Clamp(t / scale * 100, 0, 100), LengthUnit.Percent);
                    var tick = new VisualElement();
                    tick.AddToClassList("mb-ov__tick");
                    hit.Add(tick);
                    bar.Add(hit);
                    Hovers.Add((hit, tick, TickText(m, t, op, v)));
                }
                row.Add(bar);
                target.Add(row);
            }
        }
        return sec;
    }

    // ---------- 3. Radar ----------

    static VisualElement ValueSection(List<ProfilePanel.RoleFit> fits)
    {
        var sec = Section("MONEYBALL-WERT · LEISTUNG IM VERHÄLTNIS ZU DEN KOSTEN", "mb-ov__value");
        var mb = ProfilePanel.ComputeValue(fits);
        var row = new VisualElement();
        row.AddToClassList("mb-ov__valuerow");
        var big = L(double.IsNaN(mb.Score) ? "–" : mb.Score.ToString("0"), "thematic-lg", "mb-ov__valuebig");
        if (!double.IsNaN(mb.Score)) big.AddToClassList(ProfilePanel.ValueClass(mb.Score) + "-text");
        row.Add(big);
        var lines = new VisualElement();
        lines.AddToClassList("mb-ov__valuelines");
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        if (mb.Best != null)
            lines.Add(L($"Leistung {mb.Perf * 100:0}: {mb.Best.Role.Name} {mb.Best.Pass}/{mb.Best.Total}" +
                        (double.IsNaN(mb.AvgPct) ? " (ohne Vergleichsbasis)" : $", Ø-Perzentil {mb.AvgPct:0}"), "body-sm", "mb-ov__valueline"));
        lines.Add(L(double.IsNaN(mb.Cost) ? "Kosten: unbekannt" :
            $"Kosten-Index {mb.Cost * 100:0} (Transferwert + Gehalt {ProfilePanel.Text("wagetext")})", "body-sm", "mb-ov__valueline"));
        lines.Add(L(double.IsNaN(mb.Age) ? "Alter: –" : $"Alter {mb.Age:0} → ×{mb.AgeF.ToString("0.00", de)}", "body-sm", "mb-ov__valueline"));
        lines.Add(L(mb.ContractEnd == null ? "Vertrag: –" :
            $"Vertrag bis {mb.ContractEnd:dd.MM.yyyy}{(double.IsNaN(mb.YearsLeft) ? "" : $" ({mb.YearsLeft.ToString("0.0", de)} J.)")} → ×{mb.ContractF.ToString("0.00", de)}",
            "body-sm", "mb-ov__valueline"));
        row.Add(lines);
        sec.Add(row);
        return sec;
    }

    static Label PctLabel(string metric, double v)
    {
        var p = Basis.Percentile(metric, v);
        var lab = L(double.IsNaN(p) ? "" : $"P{p:0}", "body-sm", "mb-ov__pct");
        lab.AddToClassList(double.IsNaN(p) ? "mb-unknown-text" : p >= 75 ? "mb-pass-text" : p >= 50 ? "mb-near-text" : "mb-low-text");
        return lab;
    }

    static VisualElement RadarSection(ProfilePanel.RoleFit selected)
    {
        var sec = Section(selected == null ? "RADAR" : $"RADAR · {selected.Role.Name.ToUpperInvariant()}", "mb-ov__radarpart");
        if (selected == null) return sec;
        sec.Add(L("Goldener Ring = Schwelle, außen = 150 %", "body-sm", "mb-popup-hint"));

        const float size = 260f;
        var chart = new VisualElement();
        chart.AddToClassList("mb-ov__radar");
        chart.style.width = size;
        chart.style.height = size;

        var axes = selected.Rows.Select(r => (r.c.Metric, ratio: Ratio(r.c.Op, r.value, r.threshold), r.ok)).ToList();
        Action<MeshGenerationContext> draw = ctx => DrawRadar(ctx, size, axes.Select(a => a.ratio).ToList());
        KeepAlive.Add(draw);
        chart.generateVisualContent = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<MeshGenerationContext>>(draw);

        // Achsenbeschriftungen
        int n = axes.Count;
        float cx = size / 2, cy = size / 2, rad = size / 2 - 46;
        for (int i = 0; i < n; i++)
        {
            var ang = -Math.PI / 2 + 2 * Math.PI * i / n;
            var lx = cx + (float)Math.Cos(ang) * (rad + 30);
            var ly = cy + (float)Math.Sin(ang) * (rad + 22);
            var lab = L(axes[i].Metric, "body-sm", "mb-ov__axis");
            lab.AddToClassList(axes[i].ok == true ? "mb-pass-text" : axes[i].ok == false ? "mb-fail-text" : "mb-unknown-text");
            lab.style.position = Position.Absolute;
            lab.style.width = 90;
            lab.style.left = lx - 45;
            lab.style.top = ly - 9;
            lab.style.unityTextAlign = TextAnchor.MiddleCenter;
            chart.Add(lab);
        }
        sec.Add(chart);
        chart.MarkDirtyRepaint();

        // Kriterienliste darunter
        foreach (var (c, threshold, value, ok) in selected.Rows)
        {
            var row = new VisualElement();
            row.AddToClassList("mb-crit");
            row.Add(L(c.Metric, "body-sm", "mb-crit__name"));
            row.Add(L(ProfilePanel.Format(c.Metric, value), "body-sm-strong", "mb-crit__val"));
            row.Add(PctLabel(c.Metric, value));
            row.Add(L($"{(c.Op == "<=" ? "≤" : "≥")} {ProfilePanel.Format(c.Metric, threshold)}", "body-sm", "mb-crit__thr"));
            var mark = L(ok == null ? "?" : ok.Value ? "✓" : "×", "body-sm-strong", "mb-crit__mark");
            mark.AddToClassList(ok == null ? "mb-unknown-text" : ok.Value ? "mb-pass-text" : "mb-fail-text");
            row.Add(mark);
            sec.Add(row);
        }
        return sec;
    }

    /// <summary>Wert relativ zur Schwelle, 0..1.5 (1 = Schwelle genau erreicht).</summary>
    static double Ratio(string op, double v, double thr)
    {
        if (double.IsNaN(v)) return 0;
        double r;
        if (op == "<=") r = v <= 0 ? 1.5 : thr / v;
        else r = thr <= 0 ? 1.5 : v / thr;
        return Math.Clamp(r, 0, 1.5);
    }

    static void DrawRadar(MeshGenerationContext ctx, float size, List<double> ratios)
    {
        var p = ctx.painter2D;
        int n = ratios.Count;
        if (n < 3) return;
        float cx = size / 2, cy = size / 2, rad = size / 2 - 46;
        Vector2 Pt(int i, double frac)
        {
            var ang = -Math.PI / 2 + 2 * Math.PI * i / n;
            return new Vector2(cx + (float)(Math.Cos(ang) * rad * frac), cy + (float)(Math.Sin(ang) * rad * frac));
        }

        // Gitter: Ringe bei 50 %, 100 % (Schwelle, gold) und 150 %
        foreach (var (frac, col, w) in new[] { (1.0 / 3, new Color(1, 1, 1, 0.10f), 1f), (1.0, new Color(1, 1, 1, 0.16f), 1f), (2.0 / 3, new Color(0.96f, 0.77f, 0.26f, 0.85f), 2f) })
        {
            p.BeginPath();
            for (int i = 0; i < n; i++) { var pt = Pt(i, frac); if (i == 0) p.MoveTo(pt); else p.LineTo(pt); }
            p.ClosePath();
            p.strokeColor = col;
            p.lineWidth = w;
            p.Stroke();
        }
        // Speichen
        p.strokeColor = new Color(1, 1, 1, 0.10f);
        p.lineWidth = 1;
        for (int i = 0; i < n; i++)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(cx, cy));
            p.LineTo(Pt(i, 1.0));
            p.Stroke();
        }
        // Spielerfläche (Skala: 1.5 = Außenring)
        p.BeginPath();
        for (int i = 0; i < n; i++) { var pt = Pt(i, ratios[i] / 1.5); if (i == 0) p.MoveTo(pt); else p.LineTo(pt); }
        p.ClosePath();
        p.fillColor = new Color(0.18f, 0.80f, 0.44f, 0.30f);
        p.Fill(FillRule.NonZero);
        p.strokeColor = new Color(0.18f, 0.80f, 0.44f, 1f);
        p.lineWidth = 2;
        p.Stroke();
    }

    // ---------- Helfer ----------

    static VisualElement Section(string title, string cls)
    {
        var sec = new VisualElement();
        sec.AddToClassList("mb-ov__section");
        sec.AddToClassList(cls);
        sec.Add(L(title, "body-sm-strong", "mb-profile__label"));
        return sec;
    }

    static VisualElement Bar(double ratio, string cls, string extra)
    {
        var bar = new VisualElement();
        bar.AddToClassList("mb-prow__bar");
        bar.AddToClassList(extra);
        var fill = new VisualElement();
        fill.AddToClassList("mb-prow__fill");
        fill.AddToClassList(cls);
        fill.style.width = new Length((float)(ratio * 100), LengthUnit.Percent);
        bar.Add(fill);
        return bar;
    }
}
