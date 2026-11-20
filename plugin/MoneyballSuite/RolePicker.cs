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

    static readonly Color Surface = new(0.075f, 0.10f, 0.09f, 0.98f);
    static readonly Color Border = new(0.18f, 0.80f, 0.44f, 0.55f);
    static readonly Color Green = new(0.18f, 0.80f, 0.44f);
    static readonly Color Gold = new(0.96f, 0.77f, 0.26f);
    static readonly Color TextSoft = new(0.62f, 0.69f, 0.65f);

    /// <summary>Element-Zeiger → Klick-Aktion (damit auch der Test-Befehl "click" unsere Elemente auslösen kann).</summary>
    public static readonly Dictionary<IntPtr, Action> Actions = new();

    static Clickable OnClick(Action a)
    {
        KeepAlive.Add(a);
        return new Clickable(DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(a));
    }

    static void Bind(VisualElement el, Action a)
    {
        el.AddManipulator(OnClick(a).Cast<IManipulator>());
        Actions[el.Pointer] = a;
    }

    static Label MakeLabel(string text, params string[] classes)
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
        if (anchor == null) return;
        Inject(anchor);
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

    static void Inject(VisualElement anchorText)
    {
        // Das Label sitzt in einem Container; wir steigen auf, bis der Elternteil eine Zeile mit mehreren Kindern ist
        // (die Kopfzeile mit Toggle, Spielerinteresse, Ansichts-Dropdown).
        var item = anchorText;
        for (int i = 0; i < 5 && item.parent != null; i++)
        {
            var p = item.parent;
            if (p.resolvedStyle.flexDirection == FlexDirection.Row && p.childCount >= 3) break;
            item = p;
        }
        var bar = item.parent;
        if (bar == null) return;
        var existing = UiDriver.WalkPublic(bar).FirstOrDefault(e => e.name == ButtonName);
        if (existing != null) { _button = existing; return; }

        var btn = new VisualElement { name = ButtonName };
        btn.AddToClassList("mb-role-button");
        btn.style.flexDirection = FlexDirection.Row;
        btn.style.alignItems = Align.Center;
        btn.style.paddingLeft = btn.style.paddingRight = 12;
        btn.style.paddingTop = btn.style.paddingBottom = 4;
        btn.style.marginRight = 12;
        btn.style.borderTopLeftRadius = btn.style.borderTopRightRadius =
            btn.style.borderBottomLeftRadius = btn.style.borderBottomRightRadius = 3;
        btn.style.borderLeftWidth = btn.style.borderRightWidth = btn.style.borderTopWidth = btn.style.borderBottomWidth = 1;
        btn.style.borderLeftColor = btn.style.borderRightColor = btn.style.borderTopColor = btn.style.borderBottomColor = Border;
        btn.style.backgroundColor = new Color(0.12f, 0.62f, 0.33f, 0.18f);

        _buttonLabel = MakeLabel("Moneyball-Rolle ›", "body-md", "global-text-primary");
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
        if (_buttonLabel.text != text) _buttonLabel.text = text;
    }

    /// <summary>Oberstes Element unterhalb des Panel-Roots (FMs Dokument mit Theme/Fonts).</summary>
    static VisualElement DocumentRoot(VisualElement el)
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

    static void OpenPopup()
    {
        var root = DocumentRoot(_button);
        if (root == null) return;
        RoleAmpel.EnsureLoaded();

        // Vollflächiger, transparenter Hintergrund: Klick daneben schließt
        var backdrop = new VisualElement { name = PopupName };
        backdrop.style.position = Position.Absolute;
        backdrop.style.left = backdrop.style.top = 0;
        backdrop.style.right = backdrop.style.bottom = 0;
        backdrop.style.backgroundColor = new Color(0, 0, 0, 0.35f);
        Bind(backdrop, ClosePopup);

        var panel = new VisualElement();
        panel.AddToClassList("mb-role-popup");
        var wb = _button.worldBound;
        panel.style.position = Position.Absolute;
        panel.style.top = wb.yMax + 6;
        // Links an der Tabelle ausrichten (Popup ist breiter als der Platz links vom Button)
        var tableBound = TableLab.PlayerTable()?.worldBound ?? wb;
        panel.style.left = Math.Max(16, tableBound.x - root.worldBound.x);
        panel.style.top = wb.yMax + 6 - root.worldBound.y;
        panel.style.backgroundColor = Surface;
        panel.style.borderLeftWidth = panel.style.borderRightWidth = panel.style.borderTopWidth = panel.style.borderBottomWidth = 1;
        panel.style.borderLeftColor = panel.style.borderRightColor = panel.style.borderTopColor = panel.style.borderBottomColor = Border;
        panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius =
            panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = 4;
        panel.style.paddingLeft = panel.style.paddingRight = panel.style.paddingTop = panel.style.paddingBottom = 14;
        // Klicks im Panel nicht zum Hintergrund durchreichen
        panel.AddManipulator(OnClick(() => { }).Cast<IManipulator>());

        var head = new VisualElement();
        head.style.flexDirection = FlexDirection.Row;
        head.style.justifyContent = Justify.SpaceBetween;
        head.style.marginBottom = 10;
        var title = MakeLabel("MONEYBALL – ROLLE WÄHLEN", "thematic-md");
        title.style.color = Gold;
        head.Add(title);
        var off = MakeLabel("Ampel aus ✕", "body-md");
        off.style.color = TextSoft;
        Bind(off, () => { RoleAmpel.Activate("aus"); ClosePopup(); });
        head.Add(off);
        panel.Add(head);

        var hint = MakeLabel(MinutesThreshold.Describe(), "body-sm");
        hint.style.color = TextSoft;
        hint.style.marginBottom = 10;
        panel.Add(hint);

        var grid = new VisualElement();
        grid.style.flexDirection = FlexDirection.Row;
        foreach (var (prefix, groupTitle) in Groups)
        {
            var roles = RoleAmpel.All().Where(r => r.Id.StartsWith(prefix + "-")).ToList();
            if (roles.Count == 0) continue;
            var col = new VisualElement();
            col.style.width = 150;
            col.style.marginRight = 10;
            var gh = MakeLabel(groupTitle.ToUpperInvariant(), "body-sm-strong");
            gh.style.color = Green;
            gh.style.marginBottom = 6;
            col.Add(gh);
            foreach (var role in roles)
            {
                var r = role;
                var short_ = r.Name.Contains("–") ? r.Name[(r.Name.IndexOf('–') + 1)..].Trim() : r.Name;
                var item = MakeLabel(short_, "body-md", "content-wrap");
                item.AddToClassList("mb-role-item");
                item.style.paddingTop = item.style.paddingBottom = 4;
                item.style.paddingLeft = 6;
                item.style.whiteSpace = WhiteSpace.Normal;
                bool active = RoleAmpel.Active?.Id == r.Id;
                item.style.color = active ? Gold : new Color(0.91f, 0.94f, 0.91f);
                if (active) item.style.backgroundColor = new Color(0.96f, 0.77f, 0.26f, 0.12f);
                Bind(item, () =>
                {
                    var res = RoleAmpel.Activate(r.Id);
                    Plugin.Logger.LogInfo(res);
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
