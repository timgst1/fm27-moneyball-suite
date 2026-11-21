using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// In-Game-Rollenauswahl: ein "Moneyball"-Button in der Kopfzeile der Spielerdatenbank
/// (neben "Nur gescoutete Spieler"). Klick öffnet eine Rollen-Matrix (Spalten = Positionsgruppen).
/// Optik kommt aus der Skin (Klassen mb-*) mit Inline-Fallbacks.
/// </summary>
internal static class RolePicker
{
    const string ButtonName = "mb-role-button";
    const string PopupName = "mb-role-popup";
    const string AnchorText = "Nur gescoutete Spieler";

    static readonly List<Delegate> KeepAlive = new();
    static VisualElement _button;
    static Label _buttonLabel;
    static VisualElement _popup;

    static readonly (string prefix, string title)[] Groups =
    {
        ("tw", "Torwart"), ("iv", "Innenverteidiger"), ("av", "Außenverteidiger"), ("wb", "Wingback"),
        ("dm", "Def. Mittelfeld"), ("zm", "Zentr. Mittelfeld"), ("fm", "Flügel (M)"), ("om", "Off. Mittelfeld"),
        ("fl", "Flügel (A)"), ("st", "Sturm"),
    };


    /// <summary>Element-Zeiger → Klick-Aktion (damit auch der Test-Befehl "click" unsere Elemente auslösen kann).</summary>
    public static readonly Dictionary<IntPtr, Action> Actions = new();

    static Clickable OnClick(Action a)
    {
        KeepAlive.Add(a);
        return new Clickable(DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(a));
    }

    internal static void Bind(VisualElement el, Action a)
    {
        el.AddManipulator(OnClick(a).Cast<IManipulator>());
        Actions[el.Pointer] = a;
    }

    internal static Label MakeLabel(string text, params string[] classes)
    {
        var l = new Label(text);
        l.AddToClassList("sitext");
        foreach (var c in classes) l.AddToClassList(c);
        return l;
    }

    /// <summary>Wird regelmäßig aufgerufen: sorgt dafür, dass der Button in der Spielerdatenbank steckt.</summary>
    public static void Tick()
    {
        if (_button != null && _button.panel != null && _button.worldBound.width > 0)
        {
            UpdateLabel();
            return;
        }
        _button = null;
        var anchor = FindAnchor();
        if (anchor != null) { Inject(anchor, 3); return; }
        // Andere Bildschirme mit Spielertabelle (z. B. Kader): neben das Ansichts-Menü der Tabelle
        var dropdown = ViewDropdown();
        if (dropdown != null) Inject(dropdown, 1);
    }

    static VisualElement FindAnchor()
    {
        var table = TableLab.PlayerTable();
        if (table == null || table.name != "playertable") return null;
        foreach (var root in UiDriver.Roots())
            foreach (var el in UiDriver.WalkPublic(root))
                if (UiDriver.TextOfPublic(el) == AnchorText && el.worldBound.width > 0)
                    return el;
        return null;
    }

    static VisualElement ViewDropdown()
    {
        var table = TableLab.PlayerTable();
        if (table == null || table.name != "playertable") return null;
        try
        {
            var dd = table.m_viewDropdown;
            if (dd == null || dd.panel == null || dd.worldBound.width <= 0) return null;
            return dd;
        }
        catch { return null; }
    }

    static void Inject(VisualElement anchorText, int minRowChildren)
    {
        // Das Label sitzt in einem Container; wir steigen auf, bis der Elternteil eine Zeile mit mehreren Kindern ist
        // (die Kopfzeile mit Toggle, Spielerinteresse, Ansichts-Dropdown).
        var item = anchorText;
        for (int i = 0; i < 5 && item.parent != null; i++)
        {
            var p = item.parent;
            if (p.resolvedStyle.flexDirection == FlexDirection.Row && p.childCount >= minRowChildren) break;
            item = p;
        }
        var bar = item.parent;
        if (bar == null) return;
        var existing = UiDriver.WalkPublic(bar).FirstOrDefault(e => e.name == ButtonName);
        if (existing != null) { _button = existing; return; }

        var btn = new VisualElement { name = ButtonName };
        btn.AddToClassList("mb-role-button");
        _buttonLabel = MakeLabel("Moneyball-Rolle ›", "body-md", "mb-role-button__label");
        btn.Add(_buttonLabel);
        Bind(btn, TogglePopup);

        bar.Insert(bar.IndexOf(item), btn);
        _button = btn;
        UpdateLabel();
        Plugin.Logger.LogInfo("Rollen-Button eingefügt.");
    }

    static void UpdateLabel()
    {
        if (_buttonLabel == null) return;
        var text = RoleAmpel.Active == null ? "Moneyball-Rolle wählen ›" : $"Moneyball: {RoleAmpel.Active.Name} ›";
        if (RoleAmpel.Active != null && !string.IsNullOrEmpty(FitFilter.Status)) text = $"Moneyball: {RoleAmpel.Active.Name} · {FitFilter.Status} ›";
        if (_buttonLabel.text != text) _buttonLabel.text = text;
        _button.EnableInClassList("mb-role-button--active", RoleAmpel.Active != null);
    }

    /// <summary>Oberstes Element unterhalb des Panel-Roots (FMs Dokument mit Theme/Fonts).</summary>
    internal static VisualElement DocumentRoot(VisualElement el)
    {
        if (el?.panel == null) return null;
        var top = el.panel.visualTree;
        var cur = el;
        while (cur.parent != null && cur.parent != top && cur.parent.Pointer != top.Pointer) cur = cur.parent;
        return cur;
    }

    static void TogglePopup()
    {
        if (_popup != null && _popup.panel != null) { ClosePopup(); return; }
        OpenPopup();
    }

    static void ClosePopup()
    {
        _popup?.RemoveFromHierarchy();
        _popup = null;
    }

    static readonly (double value, string label)[] FitLevels = { (0, "Kein Filter"), (0.75, "Filter ≥ 75 %"), (1, "Filter 100 %") };

    // Optik: Klassen mb-* in skin/MoneyballSuite/main.uss. Im Code nur Positionierung.
    static void OpenPopup()
    {
        var root = DocumentRoot(_button);
        if (root == null) return;
        RoleAmpel.EnsureLoaded();

        // Vollflächiger Hintergrund: Klick daneben schließt
        var backdrop = new VisualElement { name = PopupName };
        backdrop.AddToClassList("mb-backdrop");
        backdrop.style.position = Position.Absolute;
        backdrop.style.left = backdrop.style.top = 0;
        backdrop.style.right = backdrop.style.bottom = 0;
        Bind(backdrop, ClosePopup);

        var panel = new VisualElement();
        panel.AddToClassList("mb-role-popup");
        var wb = _button.worldBound;
        var tableBound = TableLab.PlayerTable()?.worldBound ?? wb;
        panel.style.position = Position.Absolute;
        panel.style.left = Math.Max(16, tableBound.x - root.worldBound.x);
        panel.style.top = wb.yMax + 6 - root.worldBound.y;
        // Klicks im Panel nicht zum Hintergrund durchreichen
        panel.AddManipulator(OnClick(() => { }).Cast<IManipulator>());

        var head = new VisualElement();
        head.AddToClassList("mb-popup-head");
        head.Add(MakeLabel("MONEYBALL – ROLLE WÄHLEN", "thematic-md", "mb-popup-title"));
        var off = MakeLabel("Ampel aus ✕", "body-md", "mb-popup-off");
        Bind(off, () => { RoleAmpel.Activate("aus"); ClosePopup(); });
        head.Add(off);
        panel.Add(head);

        // Zeile: Minuten-Info links, Fit-Hervorhebung rechts
        var bar = new VisualElement();
        bar.AddToClassList("mb-popup-bar");
        bar.Add(MakeLabel(MinutesThreshold.Describe(), "body-sm", "mb-popup-hint"));
        var chips = new VisualElement();
        chips.AddToClassList("mb-chips");
        chips.Add(MakeLabel("Alle Spieler der Suche filtern:", "body-sm", "mb-popup-hint"));
        foreach (var (value, label) in FitLevels)
        {
            var v = value;
            var chip = MakeLabel(label, "body-sm", "mb-chip");
            chip.EnableInClassList("mb-chip--active", Math.Abs(RoleAmpel.FitMin - v) < 1e-6);
            Bind(chip, () => { RoleAmpel.SetFitMin(v); ClosePopup(); OpenPopup(); });
            chips.Add(chip);
        }
        bar.Add(chips);
        panel.Add(bar);

        // Zeile: eigene Liga-Stufe (welche Ligen gescoutet werden) + Vergleichsbasis für Perzentile
        var bar2 = new VisualElement();
        bar2.AddToClassList("mb-popup-bar");
        var tierChips = new VisualElement();
        tierChips.AddToClassList("mb-chips");
        tierChips.Add(MakeLabel("Meine Stufe – Ligen scouten bis:", "body-sm", "mb-popup-hint"));
        for (int t = 0; t < 3; t++)
        {
            var tier = t;
            var chip = MakeLabel(t == 2 ? "Semi-Pro (alle)" : LeagueTiers.Name(t), "body-sm", "mb-chip");
            chip.EnableInClassList("mb-chip--active", Settings.Tier == tier);
            Bind(chip, () => { Settings.Tier = tier; ClosePopup(); OpenPopup(); });
            tierChips.Add(chip);
        }
        bar2.Add(tierChips);
        var basisChips = new VisualElement();
        basisChips.AddToClassList("mb-chips");
        basisChips.Add(MakeLabel(Basis.Describe(), "body-sm", "mb-popup-hint"));
        var basisChip = MakeLabel(BasisRunner.Running ? "Erfassung läuft …" : "Vergleichsbasis erfassen (~3 Min.)", "body-sm", "mb-chip");
        Bind(basisChip, () => { Plugin.Logger.LogInfo(BasisRunner.Start()); ClosePopup(); });
        basisChips.Add(basisChip);
        bar2.Add(basisChips);
        panel.Add(bar2);

        var grid = new VisualElement();
        grid.AddToClassList("mb-role-grid");
        foreach (var (prefix, groupTitle) in Groups)
        {
            var roles = RoleAmpel.All().Where(r => r.Id.StartsWith(prefix + "-")).ToList();
            if (roles.Count == 0) continue;
            var col = new VisualElement();
            col.AddToClassList("mb-role-column");
            col.Add(MakeLabel(groupTitle.ToUpperInvariant(), "body-sm-strong", "mb-group-title"));
            foreach (var role in roles)
            {
                var r = role;
                var short_ = r.Name.Contains("–") ? r.Name[(r.Name.IndexOf('–') + 1)..].Trim() : r.Name;
                var item = MakeLabel(short_, "body-md", "mb-role-item");
                item.EnableInClassList("mb-role-item--active", RoleAmpel.Active?.Id == r.Id);
                Bind(item, () =>
                {
                    Plugin.Logger.LogInfo(RoleAmpel.Activate(r.Id));
                    ClosePopup();
                });
                col.Add(item);
            }
            grid.Add(col);
        }
        panel.Add(grid);

        backdrop.Add(panel);
        root.Add(backdrop);
        _popup = backdrop;
    }

    /// <summary>Für Tests ohne Maus: Popup öffnen/schließen.</summary>
    public static string Toggle()
    {
        if (_button == null) return "Button nicht vorhanden (Spielerdatenbank offen?).";
        TogglePopup();
        return _popup == null ? "Popup geschlossen." : "Popup offen.";
    }
}
