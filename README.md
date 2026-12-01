# Moneyball Scouting Suite für FM27

Eigener Skin + In-Game-Plugin für Football Manager 27, der FM in eine datengetriebene
Moneyball-Scouting-Suite verwandelt.

## Funktionen

- **Skin** „Moneyball Suite“: ruhige dunkle Optik in Grün/Gold, dezente Tabellen.
- **Rollen-Ampel** in der Spielerdatenbank und in der Kaderansicht: Moneyball-Knopf → Rolle wählen
  (47 Rollen), Tabelle wechselt auf eine Ansicht mit den Kennzahlen der Rolle, Fit-Spalte („4/5“) und Ampelfarben.
- **Filter über alle Spieler der Suche** (≥ 75 % / 100 % Fit), optional nur Ligen bis zur eigenen
  **Liga-Stufe** (Elite / Pro / Semi-Pro).
- **Minuten-Schwelle**, die mit dem Saisonfortschritt wächst (volle Saison: 2000 Minuten).
- **Profil-Panel** im Spielerprofil: beste Rollen, Kriterien, Liga-Stufe, **Moneyball-Wert** (0–100).
- **Gesamtansicht „Alle Visualisierungen“**: Rollen-Fit aller Rollen, alle 30 Kennzahlen mit
  Perzentilen und Rollen-Schwellen (Tooltip beim Überfahren), Radar der gewählten Rolle.

Die Rollen-Kriterien stammen aus dem Guide „FM27 Moneyball Made Simple“ von Kempi
(`plugin/MoneyballSuite/data/roles.json`). Bitte nur privat teilen – für eine Veröffentlichung
wäre seine Erlaubnis nötig.

## Einrichtung (Windows)

### 1. Voraussetzungen

- **Football Manager 27** (Steam), einmal gestartet.
- **BepInEx 6.0.0-be.793, IL2CPP, win-x64** (Bleeding-Edge-Build von builds.bepinex.dev):
  Inhalt des Archivs in den FM27-Spielordner entpacken (dorthin, wo `fm.exe` liegt).
  FM einmal starten und warten, bis das Hauptmenü erscheint – beim ersten Start erzeugt BepInEx
  die Interop-Dateien (`BepInEx\interop`), das dauert einige Minuten.
- **.NET 8 SDK** (zum Bauen des Plugins).

Empfehlung: in `BepInEx\config\BepInEx.cfg` unter `[Logging.Console]` `Enabled = false` setzen.
Das Konsolenfenster kann FM sonst einfrieren, wenn man hineinklickt.

### 2. Plugin bauen und installieren

```powershell
dotnet build plugin\MoneyballSuite -c Release
```

Der Build kopiert `MoneyballSuite.dll`, `roles.json` und `leagues.json` nach
`<FM27>\BepInEx\plugins\MoneyballSuite`. Liegt FM27 nicht im Steam-Standardordner:

```powershell
dotnet build plugin\MoneyballSuite -c Release -p:FMDir="D:\Spiele\Football Manager 27"
```

FM muss dabei geschlossen sein (es sperrt die DLL).

### 3. Skin installieren

```powershell
.\tools\deploy-skin.ps1
```

Kopiert den Skin nach `Dokumente\Sports Interactive\Football Manager 27\skins\MoneyballSuite`.
Anschließend in den FM-Einstellungen den Skin „Moneyball Suite“ auswählen.

## Benutzung

- **Spielerdatenbank / Kader:** Knopf „Moneyball-Rolle wählen ›“ (neben „Nur gescoutete Spieler“ bzw.
  dem Ansichts-Menü) → Rolle wählen. Im Popup: Filterstufe, eigene Liga-Stufe und
  „Vergleichsbasis erfassen“ (für Perzentile, ~4 Minuten, nur in der Spielerdatenbank).
- **Spielerprofil:** das Moneyball-Panel ersetzt das Attribut-Radar („Radar zeigen ›“ schaltet um),
  „Alle Visualisierungen ›“ öffnet die Gesamtansicht.

Einstellungen und Vergleichsbasis liegen in `<FM27>\BepInEx\config\MoneyballSuite\`.

## Projektaufbau

| Ordner | Inhalt |
|---|---|
| `skin/MoneyballSuite` | Skin (`skin.json` + `main.uss`): FM-Design-Tokens und Klassen der Plugin-Elemente |
| `plugin/MoneyballSuite` | BepInEx-Plugin (C#), Daten in `data/` (Rollen, Liga-Stufen) |
| `tools/` | Deploy-Skript, Entwicklungswerkzeuge (Befehlskanal `fmcmd.ps1`, Neustart, Extraktion) |
| `docs/fm27-internals.md` | Erkenntnisse über FM27-Interna (UI Toolkit, Tabellen, Bindungen, Fallstricke) |

Die Entwicklungsskripte in `tools/` gehen vom Steam-Standardpfad aus.
