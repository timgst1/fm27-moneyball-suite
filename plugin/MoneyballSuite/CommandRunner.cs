using System;
using System.IO;
using UnityEngine;

namespace MoneyballSuite;

/// <summary>
/// Datei-basierter Befehlskanal für die Entwicklung: Befehle in cmd.txt schreiben,
/// Ergebnisse landen in result.txt (und im BepInEx-Log). Läuft im Unity-Hauptthread.
///
/// Befehle (eine Zeile pro Befehl):
///   skins                 – Skin-Katalog anzeigen
///   rescan                – Skin-Ordner neu einlesen
///   select &lt;id&gt;           – Skin auswählen und anwenden
///   reload                – Skins neu laden (nach USS-Änderungen)
///   manifest &lt;pfad&gt;       – skin.json mit FMs Parser testen
///   shot &lt;pfad.png&gt;       – Screenshot des Spielfensters
/// </summary>
public class CommandRunner : MonoBehaviour
{
    public CommandRunner(IntPtr ptr) : base(ptr) { }

    public static readonly string Dir = Path.Combine(BepInEx.Paths.ConfigPath, "MoneyballSuite");
    public static readonly string CommandFile = Path.Combine(Dir, "cmd.txt");
    public static readonly string ResultFile = Path.Combine(Dir, "result.txt");

    float _next;
    static bool _hoverWarned;

    void Awake()
    {
        Directory.CreateDirectory(Dir);
    }

    void Update()
    {
        // Tooltips der Gesamtansicht brauchen jeden Frame die Mausposition
        if (ProfileOverlay.IsOpen)
        {
            try { ProfileOverlay.HoverTick(); }
            catch (Exception e) { if (!_hoverWarned) { _hoverWarned = true; Plugin.Logger.LogWarning("Hover: " + e); } }
        }

        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;

        try { RoleAmpel.Tick(); }
        catch (Exception e) { Plugin.Logger.LogWarning("Ampel: " + e.Message); RoleAmpel.Active = null; }
        try { FitFilter.Tick(); }
        catch (Exception e) { Plugin.Logger.LogWarning("FitFilter: " + e); FitFilter.Cancel(); }
        try { RolePicker.Tick(); }
        catch (Exception e) { Plugin.Logger.LogWarning("RolePicker: " + e.Message); }
        try { BasisRunner.Tick(); }
        catch (Exception e) { Plugin.Logger.LogWarning("BasisRunner: " + e); BasisRunner.Cancel(); }
        try { ProfilePanel.Tick(); }
        catch (Exception e) { Plugin.Logger.LogWarning("ProfilePanel: " + e); }

        if (!File.Exists(CommandFile)) return;

        string[] lines;
        try
        {
            lines = File.ReadAllLines(CommandFile);
            File.Delete(CommandFile);
        }
        catch (IOException) { return; }

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            string result;
            try { result = Execute(line); }
            catch (Exception e) { result = "FEHLER: " + e; }
            var entry = $"[{DateTime.Now:HH:mm:ss}] > {line}\n{result}\n";
            Plugin.Logger.LogInfo(entry);
            File.AppendAllText(ResultFile, entry);
        }
    }

    static string Execute(string line)
    {
        var sp = line.IndexOf(' ');
        var cmd = (sp < 0 ? line : line[..sp]).ToLowerInvariant();
        var arg = sp < 0 ? "" : line[(sp + 1)..].Trim();
        switch (cmd)
        {
            case "ping": return "pong";
            case "skins": return SkinBridge.Describe();
            case "rescan": return SkinBridge.Rescan();
            case "select": return SkinBridge.Select(arg);
            case "reload": return SkinBridge.Reload();
            case "manifest": return SkinBridge.TestManifest(arg);
            case "texts": return UiDriver.DumpTexts(arg);
            case "tree":
            {
                // tree <tiefe> [starttext]
                var parts = arg.Split(' ', 2);
                var depth = int.TryParse(parts[0], out var d) ? d : 6;
                return UiDriver.DumpTree(parts.Length > 1 ? parts[1] : null, depth);
            }
            case "click":
            {
                // click <text> | click #<n> <text>
                var nth = 0;
                if (arg.StartsWith("#") && arg.IndexOf(' ') > 0 && int.TryParse(arg[1..arg.IndexOf(' ')], out var n))
                { nth = n; arg = arg[(arg.IndexOf(' ') + 1)..]; }
                return UiDriver.Click(arg, nth);
            }
            case "submit": return UiDriver.Submit(arg);
            case "views": return ViewManager.List();
            case "delviews": return ViewManager.Delete(string.IsNullOrEmpty(arg) ? "Kopie von" : arg);
            case "mbminutes": return MinutesThreshold.Describe();
            case "mbpick": return RolePicker.Toggle();
            case "mbfilter":
            {
                // mbfilter <minFit 0..1>  – echter Filter über alle Spieler für die aktive Rolle
                if (RoleAmpel.Active == null) return "Keine Rolle aktiv.";
                var min = string.IsNullOrEmpty(arg) ? 1.0 : double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture);
                return FitFilter.Start(RoleAmpel.Active, min);
            }
            case "mbfilterstatus": return FitFilter.Status;
            case "mbtrunc": return FitFilter.Truncate();
            case "mbswap": { var p = arg.Split(' '); return FitFilter.Swap(int.Parse(p[0]), int.Parse(p[1]), p.Length > 2 ? p[2] : "internal"); }
            case "probe": return SortProbe.Start(arg);
            case "probecmp": return SortProbe.Compare(string.IsNullOrEmpty(arg) ? 8 : int.Parse(arg));
            case "mbsort":
            {
                // mbsort <spalten-id> <true|false>
                var p = arg.Split(' ');
                return RoleAmpel.SortBy(p[0], p.Length > 1 && bool.Parse(p[1]));
            }
            case "mbsortmode": RoleAmpel.SortMode = arg; return "Sortiermodus = " + arg;
            case "mbsortflag": RoleAmpel.SortDescendingFlag = bool.Parse(arg); return "Sortier-Flag = " + arg;
            case "mbfit": return RoleAmpel.SetFitMin(double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture));
            case "mbroles": return RoleAmpel.List();
            case "mbreload": return RoleAmpel.Load();
            case "mbrole": return RoleAmpel.Activate(arg);
            case "rowdump": return RoleAmpel.RowDump(string.IsNullOrEmpty(arg) ? 2 : int.Parse(arg));
            case "mbview":
            {
                // mbview <gruppe>  (alle, tw, av, iv, dm, zm, fl, om, st)
                var t = TableLab.PlayerTable();
                return t == null ? "Keine Tabelle sichtbar." : MoneyballViews.Apply(t, string.IsNullOrEmpty(arg) ? "alle" : arg);
            }
            case "templates": return TableLab.ListTemplates(arg);
            case "tables": return TableLab.ListTables();
            case "tablestate": return TableLab.TableState();
            case "bindinfo": return ProfileLab.BindInfo(arg);
            case "rowbind": return ProfileLab.RowBind(arg);
            case "probebind": return ProfileLab.ProbeBind(arg);
            case "probetext": return ProfileLab.ProbeText(arg);
            case "openlink": return ProfileLab.OpenLink(arg);
            case "mbbasis": return arg == "status" ? Basis.Describe() : BasisRunner.Start();
            case "mbtier":
                if (int.TryParse(arg, out var tierArg)) Settings.Tier = tierArg;
                return $"Meine Stufe: {LeagueTiers.Name(Settings.Tier)}";
            case "mbleagues": return FitFilter.LeagueReport();
            case "mbleague":
            {
                // mbleague <Land>|<Liga> – Zuordnung testen
                var p = arg.Split('|');
                return p.Length < 2 ? "Format: mbleague Land|Liga" : $"{p[1]} ({p[0]}) → {LeagueTiers.Name(LeagueTiers.Of(p[0], p[1]))}";
            }
            case "inject":
            {
                // inject <vonSpalte> <neueId>
                var p = arg.Split(' ');
                return TableLab.Inject(p[0], p[1]);
            }
            case "addcol":
            {
                // addcol <id> [index] [tabelle]
                var p = arg.Split(' ');
                return TableLab.AddColumn(p[0], p.Length > 1 ? int.Parse(p[1]) : 0, p.Length > 2 ? int.Parse(p[2]) : 0);
            }
            case "cells":
            {
                // cells <tabelle> <spalte> [n]
                var p = arg.Split(' ');
                return TableLab.Cells(int.Parse(p[0]), int.Parse(p[1]), p.Length > 2 ? int.Parse(p[2]) : 5);
            }
            case "shot":
                ScreenCapture.CaptureScreenshot(arg);
                return "Screenshot angefordert: " + arg;
            default: return "Unbekannter Befehl: " + cmd;
        }
    }
}
