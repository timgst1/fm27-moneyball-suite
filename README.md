# Moneyball Scouting Suite für FM27

Eigener Skin + In-Game-Plugin für Football Manager 27, der FM in eine datengetriebene
Moneyball-Scouting-Suite verwandelt.

## Architektur

| Schicht | Technik | Zweck |
|---|---|---|
| `skin/MoneyballSuite` | Offizielles Skin-System (`skin.json` + USS) | Optik: Analysten-Terminal-Look, Farben, Typografie, Dichte |
| `plugin/` | BepInEx 6 (IL2CPP) Plugin, C# | Funktionen: eigene Kennzahlen, Ansichten, Spalten, Shortlists |
| `tools/` | PowerShell-Skripte | Deploy in den FM-Skin-/Plugin-Ordner |
| `docs/` | Notizen | Erkenntnisse über FM27-Interna |

## Pfade

- Spiel: `C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27`
- Skins: `Documents\Sports Interactive\Football Manager 27\skins\<Skin>\skin.json`

## Deploy

```powershell
.\tools\deploy-skin.ps1
```
