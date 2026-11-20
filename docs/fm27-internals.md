# FM27 Interna – Erkenntnisse

Stand: 2026-11-20, Spielversion mit Unity `6000.3.18f1-custom`, IL2CPP.

## UI-Technik
- Unity UI Toolkit (UXML + USS), ausgeliefert als Addressables-Bundles in
  `fm_Data\StreamingAssets\aa\StandaloneWindows64` (LZ4-komprimiert, `UnityFS`).
- Relevante Bundles: `ui-styles_*` (USS), `ui-visualtreeassets_*` (UXML),
  `ui-tableviews`, `ui-tablefactories`, `ui-panelids`, `ui-iconspriteatlases_*`.
- Haupt-Stylesheets laut Metadaten: `Assets/UIAssets/Styles/SIStyles.uss`, `SI.Lattice.uss`.
- Eigene Element-Klassen mit Präfix `si…` (`sitext`, `siscrollview`, `sislider`, `sitooltip`, …).

## Offizielles Skin-System (aus `global-metadata.dat`)
- Klassen: `GameUISkinManager`, `SkinCatalog`, `SkinManifest` (`Sheets`), `TrackingSkinAssetLoader`
  (lädt Texturen + Fonts per absolutem Pfad), `FontManagerOriginalProvider` (Font-Familien überschreibbar).
- Ordner: `skins/<Skin>/skin.json`. Fehlertexte:
  - `[Skins] Failed to parse skin.json: …`
  - `skin.json is malformed or lists no sheets.`
  - `listed sheet '…': …`
- **Hot-Reload existiert**: `SkinReloadInput` / `OnReloadPerformed` / `SkinReloadReport` → Skin im laufenden Spiel neu laden.
- Auswahl in den Einstellungen (`SelectedSkin`, `savedSkinId`).

## Design-Tokens (extrahiert mit tools/extract/dump_uss.py)
- Stylesheets sind Unity-`StyleSheet`-MonoBehaviours mit Typetree in `ui-styles_assets_common/default`.
- Zentrale Tokens als Custom Properties unter `:root` in `FigmaStyleVariables` (1750 Variablen):
  `--colours-ui-*` (Flächen), `--brand-theme-*` / `--colours-brand-foundation-*` (FM-Lila),
  `--global-*` (Text, Abstände, Radien), `--data-tables-*` (Tabellen), `--colours-linear-scale-*` (Bewertungsskalen).
- → Theming = Tokens in `:root` überschreiben (siehe skin/MoneyballSuite/main.uss).
- Eingebaute Properties tragen nur numerische `StylePropertyId`s (z. B. 458752 = Gruppe 7/Index 0) → Mapping per Plugin zur Laufzeit dumpen.

## BepInEx
- BepInEx 6.0.0-be.793 (IL2CPP) läuft mit FM27: Interop-Generierung ok, Chainloader startet.
- Logs: `BepInEx\LogOutput.log`; Unity-Log: `%USERPROFILE%\AppData\LocalLow\Sports Interactive\Football Manager 27\Player.log`.

## skin.json (verifiziert mit FMs eigenem Parser `SkinManifest.TryParse`)
```json
{ "Name": "Moneyball Suite", "Sheets": ["main.uss"] }
```
- Schlüssel sind **case-sensitiv in PascalCase** (`Name`, `Sheets`). `name`/`sheets` werden still ignoriert → Skin erscheint nicht.
- Skin-ID = Ordnername. Skin-API: `FM.Lattice.LatticeSubsystem` (`Skins`, `SelectSkin(id)`, `ApplySelectedSkin()`, `ReloadSkins()`), Katalog `SkinCatalog.Rescan()`.

## Plugin-Befehlskanal (Entwicklung)
Zeilen in `BepInEx\config\MoneyballSuite\cmd.txt` schreiben (UTF-8 ohne BOM), Ergebnis in `result.txt`:
`ping`, `skins`, `rescan`, `select <id>`, `reload`, `manifest <pfad>`, `shot <pfad.png>`.

## Offene Fragen
- Exakte Felder von `skin.json` (vermutlich `name` + `sheets`), Hotkey für Reload.
- USS-Variablen/Klassen der Standardoberfläche → Bundles entpacken (UnityPy / AssetRipper).
- Log-Pfad für `[Skins]`-Meldungen.
