using System.Text;
using FM.Lattice;
using HarmonyLib;

namespace MoneyballSuite;

/// <summary>Zugriff auf FM27s eingebautes Skin-System (FM.Lattice.LatticeSubsystem).</summary>
internal static class SkinBridge
{
    public static LatticeSubsystem Lattice;

    public static string Describe()
    {
        if (Lattice == null) return "LatticeSubsystem noch nicht initialisiert.";
        var sb = new StringBuilder();
        var applied = Lattice.AppliedSkin;
        sb.AppendLine($"HasSkins={Lattice.HasSkins} Applied={(applied == null ? "<default>" : applied.Id)} Default='{Lattice.DefaultSkinDisplayName}'");
        var catalog = Lattice.Skins;
        if (catalog == null) { sb.Append("Kein SkinCatalog."); return sb.ToString(); }
        sb.AppendLine($"SkinsRoot={catalog.m_skinsRoot}");
        var skins = catalog.m_skins;
        for (int i = 0; skins != null && i < skins.Count; i++)
        {
            var s = skins[i];
            sb.AppendLine($"  skin id='{s.Id}' name='{s.DisplayName}'");
        }
        return sb.ToString().TrimEnd();
    }

    public static string Rescan()
    {
        if (Lattice?.Skins == null) return "Kein Katalog.";
        Lattice.Skins.Rescan();
        return Describe();
    }

    public static string Select(string id)
    {
        if (Lattice == null) return "Lattice fehlt.";
        Lattice.SelectSkin(id);
        Lattice.ApplySelectedSkin();
        return "Ausgewählt: " + id + "\n" + Describe();
    }

    public static string Reload()
    {
        if (Lattice == null) return "Lattice fehlt.";
        Lattice.ReloadSkins();
        return "Neu geladen.\n" + Describe();
    }

    public static string TestManifest(string path)
    {
        var json = System.IO.File.ReadAllText(path);
        var ok = SkinManifest.TryParse(json, out var manifest);
        if (!ok || manifest == null) return $"TryParse=false für {path}";
        var sheets = manifest.Sheets;
        var list = new StringBuilder();
        for (int i = 0; sheets != null && i < sheets.Length; i++) list.Append(sheets[i]).Append(' ');
        return $"TryParse=true Name='{manifest.Name}' Sheets=[{list.ToString().Trim()}]";
    }
}

[HarmonyPatch(typeof(LatticeSubsystem), nameof(LatticeSubsystem.Initialise))]
internal static class LatticeInitPatch
{
    static void Postfix(LatticeSubsystem __instance)
    {
        SkinBridge.Lattice = __instance;
        Plugin.Logger.LogInfo("LatticeSubsystem initialisiert.\n" + SkinBridge.Describe());
    }
}

[HarmonyPatch(typeof(LatticeSubsystem), nameof(LatticeSubsystem.ApplySelectedSkin))]
internal static class LatticeApplyPatch
{
    static void Postfix(LatticeSubsystem __instance)
    {
        SkinBridge.Lattice ??= __instance;
        var a = __instance.AppliedSkin;
        Plugin.Logger.LogInfo($"ApplySelectedSkin -> {(a == null ? "<default>" : a.Id)}");
    }
}
