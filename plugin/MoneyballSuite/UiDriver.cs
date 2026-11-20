using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Liest den UI-Toolkit-Baum von FM27 und löst Klicks aus – Entwicklungswerkzeug,
/// damit Claude ohne Maus durch das Spiel navigieren und Screens prüfen kann.
/// </summary>
internal static class UiDriver
{
    public static List<VisualElement> Roots()
    {
        var roots = new List<VisualElement>();
        var docs = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<UIDocument>());
        foreach (var o in docs)
        {
            var doc = o.TryCast<UIDocument>();
            var root = doc?.rootVisualElement;
            if (root == null) continue;
            // Mehrere Dokumente teilen sich oft ein Panel → nach visualTree deduplizieren
            var tree = root.panel?.visualTree ?? root;
            if (!roots.Any(r => r.Pointer == tree.Pointer)) roots.Add(tree);
        }
        return roots;
    }

    static bool IsShown(VisualElement e)
    {
        if (!e.visible) return false;
        var rs = e.resolvedStyle;
        if (rs.display == DisplayStyle.None || rs.opacity <= 0.01f) return false;
        var b = e.worldBound;
        return b.width > 0 && b.height > 0;
    }

    static readonly System.Text.RegularExpressions.Regex RichTag = new("<[^>]+>");

    static string TextOf(VisualElement e)
    {
        var t = e.TryCast<TextElement>();
        var s = t?.text;
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = RichTag.Replace(s, "").Replace('\n', ' ').Trim();
        return s.Length == 0 ? null : s;
    }

    public static string TextOfPublic(VisualElement e) => TextOf(e);
    public static IEnumerable<VisualElement> WalkPublic(VisualElement root) => Walk(root).Select(x => x.el);

    static string Classes(VisualElement e)
    {
        var sb = new StringBuilder();
        // GetClasses() liefert intern die List<string> m_ClassList → direkt indizieren
        var list = e.GetClasses().TryCast<Il2CppSystem.Collections.Generic.List<string>>();
        if (list == null) return "";
        for (int i = 0; i < list.Count; i++) sb.Append('.').Append(list[i]);
        return sb.ToString();
    }

    static IEnumerable<(VisualElement el, int depth)> Walk(VisualElement root, int depth = 0)
    {
        yield return (root, depth);
        for (int i = 0; i < root.childCount; i++)
            foreach (var x in Walk(root.ElementAt(i), depth + 1))
                yield return x;
    }

    /// <summary>Alle sichtbaren Texte mit Position (kompakt).</summary>
    public static string DumpTexts(string filter)
    {
        var sb = new StringBuilder();
        var roots = Roots();
        sb.AppendLine($"Panels: {roots.Count}");
        foreach (var root in roots)
            foreach (var (el, _) in Walk(root))
            {
                if (!IsShown(el)) continue;
                var text = TextOf(el);
                if (text == null) continue;
                if (!string.IsNullOrEmpty(filter) && text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var b = el.worldBound;
                sb.AppendLine($"[{(int)b.x},{(int)b.y} {(int)b.width}x{(int)b.height}] '{text}'  #{el.name}{Classes(el)}");
            }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Struktur-Dump (Namen/Klassen) eines Teilbaums, begrenzt auf maxDepth.</summary>
    public static string DumpTree(string startText, int maxDepth)
    {
        var sb = new StringBuilder();
        foreach (var root in Roots())
        {
            VisualElement start = root;
            if (!string.IsNullOrEmpty(startText))
            {
                start = FindByText(root, startText);
                if (start == null) continue;
                for (int i = 0; i < 3 && start.parent != null; i++) start = start.parent;
            }
            foreach (var (el, d) in Walk(start))
            {
                if (d > maxDepth || !IsShown(el)) continue;
                var text = TextOf(el);
                sb.Append(new string(' ', d * 2))
                  .Append(el.GetIl2CppType().Name).Append(" #").Append(el.name).Append(Classes(el));
                if (text != null) sb.Append("  '").Append(text.Length > 60 ? text[..60] + "…" : text).Append('\'');
                sb.AppendLine();
            }
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Erstes sichtbares Element mit diesem Text in allen Panels.</summary>
    public static VisualElement Find(string text)
    {
        foreach (var root in Roots())
        {
            var el = FindByText(root, text);
            if (el != null) return el;
        }
        return null;
    }

    static VisualElement FindByText(VisualElement root, string text)
    {
        VisualElement best = null;
        foreach (var (el, _) in Walk(root))
        {
            if (!IsShown(el)) continue;
            var t = TextOf(el);
            if (t == null) continue;
            if (string.Equals(t, text, StringComparison.OrdinalIgnoreCase)) return el;
            if (best == null && t.StartsWith(text, StringComparison.OrdinalIgnoreCase)) best = el;
        }
        return best;
    }

    /// <summary>Klickt das Element mit diesem Text (bzw. den nächsten klickbaren Vorfahren).</summary>
    public static string Click(string text, int nth = 0)
    {
        VisualElement target = null;
        int seen = 0;
        foreach (var root in Roots())
            foreach (var (el, _) in Walk(root))
            {
                if (!IsShown(el)) continue;
                var t = TextOf(el);
                if (t == null || !string.Equals(t, text, StringComparison.OrdinalIgnoreCase)) continue;
                if (seen++ == nth) { target = el; break; }
            }
        if (target == null) return $"Kein sichtbares Element mit Text '{text}' (#{nth}).";

        var log = new StringBuilder();
        // 0) Plugin-eigene Elemente (RolePicker) direkt auslösen
        for (var e = target; e != null; e = e.parent)
            if (RolePicker.Actions.TryGetValue(e.Pointer, out var act)) { act(); return $"Plugin-Klick auf #{e.name}"; }
        // 1) Button mit Clickable im Pfad nach oben?
        for (var e = target; e != null; e = e.parent)
        {
            var btn = e.TryCast<Button>();
            if (btn?.clickable != null)
            {
                var evt = ClickEvent.GetPooled();
                evt.target = btn.Cast<IEventHandler>();
                btn.clickable.SimulateSingleClick(evt, 0);
                return $"Button-Klick auf #{btn.name}{Classes(btn)}";
            }
        }
        // 2) Allgemeiner Fall: ClickEvent + NavigationSubmitEvent an Element und Vorfahren senden
        var hops = 0;
        for (var e = target; e != null && hops < 4; e = e.parent, hops++)
        {
            var click = ClickEvent.GetPooled();
            click.target = e.Cast<IEventHandler>();
            e.SendEvent(click);
            log.Append($"ClickEvent -> #{e.name}{Classes(e)}; ");
            if (e.focusable) break;
        }
        return log.ToString();
    }

    /// <summary>NavigationSubmitEvent (Enter/A-Taste) auf das Element mit Text.</summary>
    public static string Submit(string text)
    {
        foreach (var root in Roots())
        {
            var el = FindByText(root, text);
            if (el == null) continue;
            for (var e = el; e != null; e = e.parent)
            {
                if (!e.focusable) continue;
                e.Focus();
                var evt = NavigationSubmitEvent.GetPooled();
                evt.target = e.Cast<IEventHandler>();
                e.SendEvent(evt);
                return $"Submit -> #{e.name}{Classes(e)}";
            }
        }
        return $"Nichts zum Bestätigen für '{text}'.";
    }
}
