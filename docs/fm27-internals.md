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

## Tabellen (verifiziert 2026-11-20)
- Spaltendefinitionen = `SI.Bindable.TableTemplate` (ScriptableObject, Bundle `ui-tablefactories`), z. B.
  `PlayerTableFactory` mit 623 `TableTemplate.RowData` (`m_rowData` + `m_rowDataLookup`).
- RowData: `m_id`, Header-Übersetzung, `m_sortBinding` (z. B. `binding.expectedgoalsper90...`),
  `m_valueBindings` (RemapInfo from→to, z. B. `binding -> binding.expectedgoalsper90.propertyvalue`),
  Zell-UXML (`m_uxmlRef`, geladen in `_Uxml_k__BackingField`).
- Verfügbare Daten (Auszug): xG/90, npxG/90, xA/90, progressive Pässe/90, Pressings/90, Key Passes/90,
  Tackles/90, Minuten, Ø-Note, Alter, Gehalt (`ContextTeamContract.Wage`), Transferwert (`TransferValueRange`),
  Vertragsende, Fähigkeit/Potenzial-Sterne. Volle Liste: `tools/extract/table_columns.py` → `vendor/extracted/PlayerTableFactory.json`.
- Sichtbare Tabelle = `SI.Bindable.StreamedTable` (Spielerdatenbank: `#playertable`), `SourceData` = Liste von
  `ReferenceTypedValue` (`FM.UI.PersonReference`). API: `EntryForColumn(id)`, `AddColumn(id, index)`, `RemoveColumn`, `OnBindItem(row, index)`.
- **Eigene Spalte funktioniert**: RowData klonen, neue ID, in `m_rowData` + `m_rowDataLookup` einfügen,
  dann `StreamedTable.AddColumn` → Spalte erscheint mit live gebundenen Werten (Plugin-Befehle `inject`, `addcol`).

## Ansichten (Views)
- Sammlung: `StreamedTable.m_streamedTableViewSettingsCollection` (Spielerdatenbank: `PlayerSearchResultsViewCollection`).
- Eigene Ansichten = JSON-Dateien unter `%USERPROFILE%\AppData\LocalLow\Sports Interactive\Football Manager 27\<Sammlung>\<Name>.json`.
- API: `CreateCustomViewFromTableConfig(name, configs)`, `view.CreateFromTableConfig(configs, true)`, `SaveCustomView`,
  `DeleteCustomView`, `StreamedTable.UpdateStreamedTableView(view)`, `QueueViewDropdownRefresh()`.
- `StreamedTable.CreateCustomView(...)` legt bei jedem Aufruf eine "Kopie von …" an → nicht verwenden.
- Plugin nutzt genau eine Ansicht "Moneyball" (Befehle `views`, `delviews <präfix>`).
- **Falle:** Nach Kopf-Sortierungen (z. B. einem Filterlauf) übernimmt `view.CreateFromTableConfig(configs, true)`
  die neuen Spalten nicht mehr – die Ansicht behält still die alten, auch `ReconfigureColumns` + `Rebuild` bauen
  dann die alten Spalten. Abhilfe: Spaltenliste prüfen und bei Abweichung `view.m_tableConfig` direkt setzen +
  `RebuildLookup(null)` (auch auf `StreamedTable.m_streamedTableView`, falls anderes Exemplar).
- Vor Sortieren/Filtern immer `BuiltColumnsMatch(ids)` prüfen; sonst treffen Kopf-Klicks die Spalten der vorherigen Ansicht.
  Diagnose: Befehl `tablestate` (IsSorting, CanBuild, `m_columnIDs`, …).
- Achtung: Die Ansicht enthält die Plugin-Spalte `mb-fit`; ohne Plugin kennt FM diese ID nicht.

## Statistik-Zeitraum
- Die Per-90-Spalten binden ohne Zeitraum (`binding.goalsper90.propertyvalue`); der Zeitraum steckt im
  Tabellenparameter `PlayerStatsScope` (TableTemplate `m_parameters`), den der Bildschirm setzt.
- In `PlayerTableFactory` gibt es keine eigenen Vorsaison-Spalten (nur Karriere-Summen, Verletzungen letzte Saison).
- Noch offen: wo die Spielerdatenbank `PlayerStatsScope` setzt und ob er sich umstellen lässt.

## Filter über alle Spieler der Suche (funktioniert, in der UI: Chips "Filter ≥ 75 %" / "Filter 100 %")
- FMs eigene Suchbedingungen sind nativ, keine Filterdateien. **Synthetische Klicks auf `SIDropdown` crashen FM** → nur `Button`/`sibutton` per Plugin klicken.
- **Sortieren zuverlässig nur per Klick auf den Spaltenkopf** (`header-button`, `clickable.SimulateSingleClick`).
  `SetSortingBinding`/`ApplySorting` wechseln die Spalte nicht zuverlässig. Neuer Kopf = absteigend; gleicher Kopf = Richtung umkehren.
  Nach einem Kopf-Klick bleibt `SortedColumn` leer → Plugin merkt sich `LastSortedCol` selbst.
- Köpfe über die x-Position der Zelle zuordnen, nicht per Zählung (Zählung ist um 1 versetzt).
- Beim Sortieren streamt FM die Sortierwerte ALLER Zeilen (max. 10.000) nach `StreamedListView.m_sortData`
  (`Values[row*cols+col]`, Index = `SourceData`-Index, Rohwerte invariant formatiert inkl. `1E-05`).
  Abgreifbar im Harmony-Prefix von `ClearSortingState`, wenn `HasReceived(0) && ReceivedAllSortingData`.
- Mehrere vollständige Datensätze können pro Sortierung ankommen (auch alte) → Kandidat wählen, der zur neuen
  Anzeige-Reihenfolge `m_indices` absteigend passt (Score ≥ 0,98) und sich von bereits erfassten Kriterien unterscheidet.
- Anzeige: `SourceData[m_indices[v]]`. Filtern = `m_indices` umordnen (Treffer zuerst, gleiche Länge) + `RefreshInternal()`.
  `SourceData` ersetzen → Absturz; `m_indices` kürzen + `Refresh()` → wird zurückgesetzt.
- Kriterien mit konstanten Sortierwerten werden übersprungen (Status nennt sie), statt den Fit zu verfälschen.
- Code: `plugin/MoneyballSuite/FitFilter.cs`; Diagnose: `SortProbe.cs` (`probe`, `probecmp`), `mbswap`, `mbtrunc`.

## Spielerprofil + Moneyball-Panel (funktioniert)
- Profil = Panel `#PlayerReport` mit `BindingRoot`; im Attribut-Block gilt `BindingRemapper person → player`.
  Neben der Info-Spalte (`#InfoBlockFrame`) sitzt das Radar in `#AttributeSpiderChartExpanded` → dort hängt das Panel.
- **Werte eines Spielers lesen:** eigenes `SIText` mit `BindingMethod<SIText>` (Kind `Direct`, `DirectBinding.Path`)
  auf `player.<feld>.propertyvalue` einhängen und **`BindToData()` aufrufen** (bindet sonst nicht von selbst).
  Der Text liefert den Rohwert invariant (`0.224232081911263`, `293`, `180`).
- Feldnamen = Wertbindung der Tabellenspalte (`RowData.ValueBindings`: `binding → binding.<feld>.propertyvalue`),
  `binding.` durch `player.` ersetzen. Alle 30 Moneyball-Kennzahlen sind so abbildbar (Befehl `rowbind <spalte>`).
- Diagnose: `bindinfo <text>` (Binding + Remapper-/Expect-Kette), `probebind <pfad>`, `probetext [bind|clear]`.
- **Mausklicks oben rechts in der Profil-Kachel kommen nicht an** (FM fängt sie ab) → Bedienelemente unten platzieren.
- **Profil per Plugin öffnen geht nicht:** synthetischer Klick auf den Spielernamen (Link im SIText) crasht FM;
  `NavigableLink.OnClickedOrSubmitted` / `m_onClickedOrSubmitted` lösen nichts aus. Zum Testen echter Mausklick.
- Code: `plugin/MoneyballSuite/ProfilePanel.cs`, Optik `.mb-profile*`, `.mb-prow*`, `.mb-crit*` in `main.uss`.
- **Gesamtansicht „Alle Visualisierungen“** (`ProfileOverlay.cs`, Optik `.mb-ov*`): Overlay am Dokument-Root mit
  Rollen-Fit aller Rollen, allen 30 Kennzahlen (Balken + goldene Marken = Rollen-Schwellen) und Radar der gewählten Rolle.
- **Eigenes Zeichnen geht:** `generateVisualContent` per `DelegateSupport.ConvertDelegate<Il2CppSystem.Action<MeshGenerationContext>>`
  setzen, Delegat am Leben halten, dann `ctx.painter2D` (`BeginPath/MoveTo/LineTo/ClosePath/Fill(FillRule.NonZero)/Stroke`).
- UI-Maßstab bei 3440×1440: Bildschirm ≈ 2265 × 945 UI-Pixel → Overlay-Höhe knapp halten (Zeilen 22 px), sonst scrollt es.

## Liga-Stufe, Vergleichsbasis, Moneyball-Wert
- **Kempis Stufen** (Elite / Pro / Semi-Pro) legen fest, *welche Ligen* gescoutet werden, nicht eigene Schwellen.
  Zuordnung in `plugin/MoneyballSuite/data/leagues.json` (Vereinsland + Liganame als Regex, deutsche FM27-Namen).
  FM27-Besonderheiten (ohne Namefix): Österreichs höchste Liga heißt „1. Liga“, Portugal „Premier League“, Rumänien „Rumäniens First League“,
  Serbien „SuperLeague“, MLS „MLS“, Belgiens 2. Liga „Challenger Pro League“ (nicht Elite!). Prüfen mit `mbleagues`.
- **Ligen aller Spieler der Suche:** Sortierbindung einer vorhandenen Spalte kurz umbiegen (`RowData.m_sortBinding`):
  `club-and-division` → `binding.Club.Division.Name`, `position` → `binding.Club.Nation.Name`; Kopf-Klick → FM streamt die Texte.
  Jede Spalte nur einmal pro Lauf (zweiter Klick kehrt nur die Richtung um, ohne neue Bindung). Danach Bindung zurücksetzen.
- Link-Texte kommen als `Base64-Block + Name` (Block = Link-Daten, endet mit `Int32-Länge + Tooltip-Text`, dazwischen
  Steuerzeichen 0x02/0x01) → `FitFilter.CleanLinkText`. Spieler ohne Verein liefern `SI.Bindable.NullReference`.
- **Vergleichsbasis** (`Basis.cs`, `BasisRunner.cs`): Verteilungen je Kennzahl (Spieler ≥ Minuten-Schwelle) → Perzentile.
  Jeder Filterlauf aktualisiert seine Kennzahlen; „Vergleichsbasis erfassen“ holt alle 29 in 5 Blöcken (~4 Min.).
  Gespeichert in `BepInEx/config/MoneyballSuite/basis.json`; eigene Stufe in `settings.json`.
- **Profil-Pfade:** `player.Club.Division.Name`, `player.Club.Nation.Name`, `player.Club.Division.Reputation`,
  `player.TransferValueRange.SortValue` (Unter- + Obergrenze, letzte 9 Ziffern = Obergrenze, interne Währung),
  `player.ContextTeamContract.Wage.SortValue` (pro Woche) / `.DisplayValue`, `player.age`,
  `player.fullcontract.EndDate` (`GameDate { Data1 = N }`: Jahr = N >> 17, Tag im Jahr = (N >> 8) & 0x1FF).
- **Moneyball-Wert** 0–100 = 100 × Leistung × (1 − 0,6 × Kosten) × Alter × Vertrag. Leistung = Fit der besten Rolle
  (mit Basis: Mittel aus Fit und Ø-Perzentil ihrer Kriterien); Kosten = 0,7 × log-Transferwert + 0,3 × log-Jahresgehalt;
  Alter ≤21 ×1,10 … >31 ×0,80; Restlaufzeit ≤1 J. ×1,10, ≤2 J. ×1,05. Eigene Gewichtung, nicht aus dem Guide.

## Kaderansicht (Mannschaft → Übersicht)
- Kadertabelle heißt ebenfalls `#playertable`, nutzt `PlayerTableFactory`, aber die Ansichtssammlung
  `FirstTeamSquadAndYouthTeamSquadCollection` → eigene „Moneyball“-Ansicht wird dort angelegt.
- Kein „Nur gescoutete Spieler“-Anker → Rollen-Knopf neben `StreamedTable.m_viewDropdown`.
- Liga-Stufe und Vergleichsbasis nur bei `PlayerSearchResultsViewCollection` (`RoleAmpel.IsSearchTable`).
- `EntryForColumn` wirft bei unbekannten Spalten-IDs (KeyNotFound) → immer in try/catch.
- Ligennamen hängen von einem installierten Namefix ab: Österreichs höchste Liga heißt ohne Namefix „1. Liga“, mit Namefix „Bundesliga“ → leagues.json führt beide Schreibweisen. Nach einem Namefix-Wechsel mit `mbleagues` prüfen.

## Offene Fragen
- Eigener Header-Text (Translation-ID → eigener Text?).
- Berechnete Werte: Binding-Pfade für eine PersonReference im Plugin auswerten (SI.Bindable-API), dann Zelltext setzen.
- Dauerhaftigkeit: Spalte bei jedem Spielstart automatisch injizieren und in gespeicherte Ansichten aufnehmen.
- Exakte Felder von `skin.json` (vermutlich `name` + `sheets`), Hotkey für Reload.
- USS-Variablen/Klassen der Standardoberfläche → Bundles entpacken (UnityPy / AssetRipper).
- Log-Pfad für `[Skins]`-Meldungen.
