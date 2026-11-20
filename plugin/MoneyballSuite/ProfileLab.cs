using System;
using System.Linq;
using System.Text;
using SI.Bindable;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoneyballSuite;

/// <summary>
/// Diagnose für das Spielerprofil: Binding-Pfade von Elementen und ihren Vorfahren
/// (BindingRemapper / BindingExpect), sowie Wert-Bindings einer Tabellenspalte.
/// </summary>
internal static class ProfileLab
{
    /// <summary>bindinfo &lt;text&gt; – Binding des Textelements + Remapper/Expect-Kette nach oben.</summary>
    public static string BindInfo(string text)
    {
        var el = UiDriver.Find(text);
        if (el == null) return $"Kein Element mit Text '{text}'.";
        var sb = new StringBuilder();
        var st = el.TryCast<SIText>();
        if (st != null)
        {
            try
            {
                var b = st.m_textBinding;
                sb.AppendLine($"SIText #{el.name}: kind={b.Kind}" + (b.Kind.ToString() == "Direct" ? $" path='{b.Direct.Path.Path}'" : ""));
            }
            catch (Exception e) { sb.AppendLine("textBinding: " + e.Message); }
        }
        int depth = 0;
        for (VisualElement e = el; e != null && depth < 60; e = e.parent, depth++)
        {
            var rm = e.TryCast<BindingRemapper>();
            if (rm != null)
            {
                var maps = rm.Mappings;
                var parts = new System.Collections.Generic.List<string>();
                for (int i = 0; maps != null && i < maps.Count; i++) parts.Add($"{maps[i].from} → {maps[i].to.Path}");
                sb.AppendLine($"  [{depth}] BindingRemapper #{e.name}: {string.Join("; ", parts)}");
                continue;
            }
            var ex = e.TryCast<BindingExpect>();
            if (ex != null)
            {
                var ps = ex.Parameters;
                var parts = new System.Collections.Generic.List<string>();
                for (int i = 0; ps != null && i < ps.Count; i++) parts.Add(ps[i].name);
                sb.AppendLine($"  [{depth}] BindingExpect #{e.name}: {string.Join(", ", parts)}");
                continue;
            }
            var typeName = e.GetIl2CppType().Name;
            if (typeName != "VisualElement" && typeName != "TemplateContainer")
                sb.AppendLine($"  [{depth}] {typeName} #{e.name}");
        }
        return sb.ToString().TrimEnd();
    }

    static readonly System.Collections.Generic.List<SIText> Probes = new();

    public static VisualElement FindByName(string name)
    {
        foreach (var root in UiDriver.Roots())
            foreach (var e in UiDriver.WalkPublic(root))
                if (e.name == name) return e;
        return null;
    }

    /// <summary>probebind &lt;pfad&gt; – SIText mit direkter Bindung in die Info-Box des Profils hängen.</summary>
    public static string ProbeBind(string path)
    {
        var host = FindByName("InfoBlockFrame");
        if (host == null) return "Keine Info-Box (#InfoBlockFrame) – Profil offen?";
        var st = new SIText();
        st.name = "mb-probe";
        var bm = new BindingMethod<SIText>();
        bm.m_kind = BindingMethodKind.Direct;
        var db = new DirectBinding();
        db.Path = new BindingPath(path);
        db.Nullable = true;
        bm.m_direct = db;
        st.TextBinding = bm;
        st.text = "…";
        host.Add(st);
        Probes.Add(st);
        return $"Probe #{Probes.Count - 1} eingehängt: {path}";
    }

    /// <summary>probetext – aktuelle Texte aller Proben (optional BindToData erzwingen mit 'bind').</summary>
    public static string ProbeText(string arg)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Probes.Count; i++)
        {
            var st = Probes[i];
            try
            {
                if (arg == "bind") st.BindToData();
                var h = st.m_bindingHandler;
                sb.AppendLine($"#{i}: '{st.text}' panel={(st.panel != null)} handler={(h == null ? "-" : h.IsBound.ToString())}");
            }
            catch (Exception e) { sb.AppendLine($"#{i}: {e.Message}"); }
        }
        if (arg == "clear") { foreach (var p in Probes) p.RemoveFromHierarchy(); Probes.Clear(); }
        return sb.Length == 0 ? "Keine Proben." : sb.ToString().TrimEnd();
    }

    // Automatisches Experiment: beim ersten Profil Proben einhängen und nach einigen Sekunden protokollieren
    static readonly string[] AutoPaths =
    {
        "player.expectedgoalsper90.propertyvalue", "person.expectedgoalsper90.propertyvalue",
        "player.minutes.propertyvalue", "player.goalsper90.propertyvalue",
        "player.height", "person.height", "player.Name",
    };
    static IntPtr _autoHost;
    static float _autoAt;
    static int _autoStage;

    public static void Tick()
    {
        var host = FindByName("InfoBlockFrame");
        if (host == null) { _autoHost = IntPtr.Zero; return; }
        if (host.Pointer != _autoHost)
        {
            _autoHost = host.Pointer;
            foreach (var p in Probes) p.RemoveFromHierarchy();
            Probes.Clear();
            foreach (var path in AutoPaths) ProbeBind(path);
            _autoAt = Time.unscaledTime + 3f;
            _autoStage = 1;
            return;
        }
        if (_autoStage == 1 && Time.unscaledTime > _autoAt)
        {
            Plugin.Logger.LogInfo("[Profil-Probe] nach 3 s:\n" + Describe());
            ProbeText("bind");
            _autoAt = Time.unscaledTime + 3f;
            _autoStage = 2;
        }
        else if (_autoStage == 2 && Time.unscaledTime > _autoAt)
        {
            Plugin.Logger.LogInfo("[Profil-Probe] nach BindToData:\n" + Describe());
            _autoStage = 3;
        }
    }

    static string Describe()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Probes.Count && i < AutoPaths.Length; i++)
            sb.AppendLine($"  {AutoPaths[i]} = '{Probes[i].text}'");
        return sb.ToString().TrimEnd();
    }

    /// <summary>openlink &lt;text&gt; – Link (z. B. Spielername) über FMs eigene Klick/Submit-Methode öffnen.</summary>
    public static string OpenLink(string arg)
    {
        // Variante vorne angeben: "a <text>" = mit Linktext als Argument, "b <text>" = Delegat direkt
        var mode = "";
        var text = arg;
        if (arg.Length > 2 && arg[1] == ' ' && "ab".Contains(arg[0])) { mode = arg[..1]; text = arg[2..]; }
        var el = UiDriver.Find(text);
        if (el == null) return $"Kein Element mit Text '{text}'.";
        for (VisualElement e = el; e != null; e = e.parent)
        {
            var link = e.TryCast<NavigableLink>();
            if (link == null) continue;
            switch (mode)
            {
                case "a":
                    link.OnClickedOrSubmitted(link.m_linkText ?? el);
                    break;
                case "b":
                    var d = link.m_onClickedOrSubmitted;
                    if (d == null) return "Kein Delegat m_onClickedOrSubmitted.";
                    d.Invoke(link);
                    break;
                default:
                    link.OnClickedOrSubmitted(link);
                    break;
            }
            return $"Link ausgelöst ({(mode == "" ? "standard" : mode)}): '{text}'";
        }
        return $"Kein NavigableLink über '{text}'.";
    }

    /// <summary>rowbind &lt;spalten-id&gt; – Wert-Bindings und Sortierbindung einer Tabellenspalte.</summary>
    public static string RowBind(string colId)
    {
        var sb = new StringBuilder();
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<TableTemplate>()))
        {
            var t = o.TryCast<TableTemplate>();
            if (t?.m_rowDataLookup == null || !t.m_rowDataLookup.ContainsKey(colId)) continue;
            var r = t.m_rowDataLookup[colId];
            var vb = r.ValueBindings;
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; vb != null && i < vb.Count; i++) parts.Add($"{vb[i].from} → {vb[i].to.Path}");
            sb.AppendLine($"{t.name}: sort='{r.SortBinding.Path}' values=[{string.Join("; ", parts)}] uxml={(r._Uxml_k__BackingField == null ? "-" : r._Uxml_k__BackingField.name)}");
        }
        return sb.Length == 0 ? $"Spalte '{colId}' in keiner Vorlage." : sb.ToString().TrimEnd();
    }
}
