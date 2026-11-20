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

## Offene Fragen
- Exakte Felder von `skin.json` (vermutlich `name` + `sheets`), Hotkey für Reload.
- USS-Variablen/Klassen der Standardoberfläche → Bundles entpacken (UnityPy / AssetRipper).
- Log-Pfad für `[Skins]`-Meldungen.
