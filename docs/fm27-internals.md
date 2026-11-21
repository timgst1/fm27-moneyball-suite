# FM27 Interna â€“ Erkenntnisse

Stand: 2026-11-20, Spielversion mit Unity `6000.3.18f1-custom`, IL2CPP.

## UI-Technik
- Unity UI Toolkit (UXML + USS), ausgeliefert als Addressables-Bundles in
  `fm_Data\StreamingAssets\aa\StandaloneWindows64` (LZ4-komprimiert, `UnityFS`).
- Relevante Bundles: `ui-styles_*` (USS), `ui-visualtreeassets_*` (UXML),
  `ui-tableviews`, `ui-tablefactories`, `ui-panelids`, `ui-iconspriteatlases_*`.
- Haupt-Stylesheets laut Metadaten: `Assets/UIAssets/Styles/SIStyles.uss`, `SI.Lattice.uss`.
- Eigene Element-Klassen mit PrÃ¤fix `siâ€¦` (`sitext`, `siscrollview`, `sislider`, `sitooltip`, â€¦).

## Offizielles Skin-System (aus `global-metadata.dat`)
- Klassen: `GameUISkinManager`, `SkinCatalog`, `SkinManifest` (`Sheets`), `TrackingSkinAssetLoader`
  (lÃ¤dt Texturen + Fonts per absolutem Pfad), `FontManagerOriginalProvider` (Font-Familien Ã¼berschreibbar).
- Ordner: `skins/<Skin>/skin.json`. Fehlertexte:
  - `[Skins] Failed to parse skin.json: â€¦`
  - `skin.json is malformed or lists no sheets.`
  - `listed sheet 'â€¦': â€¦`
- **Hot-Reload existiert**: `SkinReloadInput` / `OnReloadPerformed` / `SkinReloadReport` â†’ Skin im laufenden Spiel neu laden.
- Auswahl in den Einstellungen (`SelectedSkin`, `savedSkinId`).

## Design-Tokens (extrahiert mit tools/extract/dump_uss.py)
- Stylesheets sind Unity-`StyleSheet`-MonoBehaviours mit Typetree in `ui-styles_assets_common/default`.
- Zentrale Tokens als Custom Properties unter `:root` in `FigmaStyleVariables` (1750 Variablen):
  `--colours-ui-*` (FlÃ¤chen), `--brand-theme-*` / `--colours-brand-foundation-*` (FM-Lila),
  `--global-*` (Text, AbstÃ¤nde, Radien), `--data-tables-*` (Tabellen), `--colours-linear-scale-*` (Bewertungsskalen).
- â†’ Theming = Tokens in `:root` Ã¼berschreiben (siehe skin/MoneyballSuite/main.uss).
- Eingebaute Properties tragen nur numerische `StylePropertyId`s (z. B. 458752 = Gruppe 7/Index 0) â†’ Mapping per Plugin zur Laufzeit dumpen.

## BepInEx
- BepInEx 6.0.0-be.793 (IL2CPP) lÃ¤uft mit FM27: Interop-Generierung ok, Chainloader startet.
- Logs: `BepInEx\LogOutput.log`; Unity-Log: `%USERPROFILE%\AppData\LocalLow\Sports Interactive\Football Manager 27\Player.log`.

## skin.json (verifiziert mit FMs eigenem Parser `SkinManifest.TryParse`)
```json
{ "Name": "Moneyball Suite", "Sheets": ["main.uss"] }
```
- SchlÃ¼ssel sind **case-sensitiv in PascalCase** (`Name`, `Sheets`). `name`/`sheets` werden still ignoriert â†’ Skin erscheint nicht.
- Skin-ID = Ordnername. Skin-API: `FM.Lattice.LatticeSubsystem` (`Skins`, `SelectSkin(id)`, `ApplySelectedSkin()`, `ReloadSkins()`), Katalog `SkinCatalog.Rescan()`.

## Plugin-Befehlskanal (Entwicklung)
Zeilen in `BepInEx\config\MoneyballSuite\cmd.txt` schreiben (UTF-8 ohne BOM), Ergebnis in `result.txt`:
`ping`, `skins`, `rescan`, `select <id>`, `reload`, `manifest <pfad>`, `shot <pfad.png>`.

## Tabellen (verifiziert 2026-11-20)
- Spaltendefinitionen = `SI.Bindable.TableTemplate` (ScriptableObject, Bundle `ui-tablefactories`), z. B.
  `PlayerTableFactory` mit 623 `TableTemplate.RowData` (`m_rowData` + `m_rowDataLookup`).
- RowData: `m_id`, Header-Ãœbersetzung, `m_sortBinding` (z. B. `binding.expectedgoalsper90...`),
  `m_valueBindings` (RemapInfo fromâ†’to, z. B. `binding -> binding.expectedgoalsper90.propertyvalue`),
  Zell-UXML (`m_uxmlRef`, geladen in `_Uxml_k__BackingField`).
- VerfÃ¼gbare Daten (Auszug): xG/90, npxG/90, xA/90, progressive PÃ¤sse/90, Pressings/90, Key Passes/90,
  Tackles/90, Minuten, Ã˜-Note, Alter, Gehalt (`ContextTeamContract.Wage`), Transferwert (`TransferValueRange`),
  Vertragsende, FÃ¤higkeit/Potenzial-Sterne. Volle Liste: `tools/extract/table_columns.py` â†’ `vendor/extracted/PlayerTableFactory.json`.
- Sichtbare Tabelle = `SI.Bindable.StreamedTable` (Spielerdatenbank: `#playertable`), `SourceData` = Liste von
  `ReferenceTypedValue` (`FM.UI.PersonReference`). API: `EntryForColumn(id)`, `AddColumn(id, index)`, `RemoveColumn`, `OnBindItem(row, index)`.
- **Eigene Spalte funktioniert**: RowData klonen, neue ID, in `m_rowData` + `m_rowDataLookup` einfÃ¼gen,
  dann `StreamedTable.AddColumn` â†’ Spalte erscheint mit live gebundenen Werten (Plugin-Befehle `inject`, `addcol`).

## Ansichten (Views)
- Sammlung: `StreamedTable.m_streamedTableViewSettingsCollection` (Spielerdatenbank: `PlayerSearchResultsViewCollection`).
- Eigene Ansichten = JSON-Dateien unter `%USERPROFILE%\AppData\LocalLow\Sports Interactive\Football Manager 27\<Sammlung>\<Name>.json`.
- API: `CreateCustomViewFromTableConfig(name, configs)`, `view.CreateFromTableConfig(configs, true)`, `SaveCustomView`,
  `DeleteCustomView`, `StreamedTable.UpdateStreamedTableView(view)`, `QueueViewDropdownRefresh()`.
- `StreamedTable.CreateCustomView(...)` legt bei jedem Aufruf eine "Kopie von â€¦" an â†’ nicht verwenden.
- Plugin nutzt genau eine Ansicht "Moneyball" (Befehle `views`, `delviews <prÃ¤fix>`).
- **Falle:** Nach Kopf-Sortierungen (z. B. einem Filterlauf) Ã¼bernimmt `view.CreateFromTableConfig(configs, true)`
  die neuen Spalten nicht mehr â€“ die Ansicht behÃ¤lt still die alten, auch `ReconfigureColumns` + `Rebuild` bauen
  dann die alten Spalten. Abhilfe: Spaltenliste prÃ¼fen und bei Abweichung `view.m_tableConfig` direkt setzen +
  `RebuildLookup(null)` (auch auf `StreamedTable.m_streamedTableView`, falls anderes Exemplar).
- Vor Sortieren/Filtern immer `BuiltColumnsMatch(ids)` prÃ¼fen; sonst treffen Kopf-Klicks die Spalten der vorherigen Ansicht.
  Diagnose: Befehl `tablestate` (IsSorting, CanBuild, `m_columnIDs`, â€¦).
- Achtung: Die Ansicht enthÃ¤lt die Plugin-Spalte `mb-fit`; ohne Plugin kennt FM diese ID nicht.

## Statistik-Zeitraum
- Die Per-90-Spalten binden ohne Zeitraum (`binding.goalsper90.propertyvalue`); der Zeitraum steckt im
  Tabellenparameter `PlayerStatsScope` (TableTemplate `m_parameters`), den der Bildschirm setzt.
- In `PlayerTableFactory` gibt es keine eigenen Vorsaison-Spalten (nur Karriere-Summen, Verletzungen letzte Saison).
- Noch offen: wo die Spielerdatenbank `PlayerStatsScope` setzt und ob er sich umstellen lÃ¤sst.

## Filter Ã¼ber alle Spieler der Suche (funktioniert, in der UI: Chips "Filter â‰¥ 75 %" / "Filter 100 %")
- FMs eigene Suchbedingungen sind nativ, keine Filterdateien. **Synthetische Klicks auf `SIDropdown` crashen FM** â†’ nur `Button`/`sibutton` per Plugin klicken.
- **Sortieren zuverlÃ¤ssig nur per Klick auf den Spaltenkopf** (`header-button`, `clickable.SimulateSingleClick`).
  `SetSortingBinding`/`ApplySorting` wechseln die Spalte nicht zuverlÃ¤ssig. Neuer Kopf = absteigend; gleicher Kopf = Richtung umkehren.
  Nach einem Kopf-Klick bleibt `SortedColumn` leer â†’ Plugin merkt sich `LastSortedCol` selbst.
- KÃ¶pfe Ã¼ber die x-Position der Zelle zuordnen, nicht per ZÃ¤hlung (ZÃ¤hlung ist um 1 versetzt).
- Beim Sortieren streamt FM die Sortierwerte ALLER Zeilen (max. 10.000) nach `StreamedListView.m_sortData`
  (`Values[row*cols+col]`, Index = `SourceData`-Index, Rohwerte invariant formatiert inkl. `1E-05`).
  Abgreifbar im Harmony-Prefix von `ClearSortingState`, wenn `HasReceived(0) && ReceivedAllSortingData`.
- Mehrere vollstÃ¤ndige DatensÃ¤tze kÃ¶nnen pro Sortierung ankommen (auch alte) â†’ Kandidat wÃ¤hlen, der zur neuen
  Anzeige-Reihenfolge `m_indices` absteigend passt (Score â‰¥ 0,98) und sich von bereits erfassten Kriterien unterscheidet.
- Anzeige: `SourceData[m_indices[v]]`. Filtern = `m_indices` umordnen (Treffer zuerst, gleiche LÃ¤nge) + `RefreshInternal()`.
  `SourceData` ersetzen â†’ Absturz; `m_indices` kÃ¼rzen + `Refresh()` â†’ wird zurÃ¼ckgesetzt.
- Kriterien mit konstanten Sortierwerten werden Ã¼bersprungen (Status nennt sie), statt den Fit zu verfÃ¤lschen.
- Code: `plugin/MoneyballSuite/FitFilter.cs`; Diagnose: `SortProbe.cs` (`probe`, `probecmp`), `mbswap`, `mbtrunc`.

## Spielerprofil + Moneyball-Panel (funktioniert)
- Profil = Panel `#PlayerReport` mit `BindingRoot`; im Attribut-Block gilt `BindingRemapper person â†’ player`.
  Neben der Info-Spalte (`#InfoBlockFrame`) sitzt das Radar in `#AttributeSpiderChartExpanded` â†’ dort hÃ¤ngt das Panel.
- **Werte eines Spielers lesen:** eigenes `SIText` mit `BindingMethod<SIText>` (Kind `Direct`, `DirectBinding.Path`)
  auf `player.<feld>.propertyvalue` einhÃ¤ngen und **`BindToData()` aufrufen** (bindet sonst nicht von selbst).
  Der Text liefert den Rohwert invariant (`0.224232081911263`, `293`, `180`).
- Feldnamen = Wertbindung der Tabellenspalte (`RowData.ValueBindings`: `binding â†’ binding.<feld>.propertyvalue`),
  `binding.` durch `player.` ersetzen. Alle 30 Moneyball-Kennzahlen sind so abbildbar (Befehl `rowbind <spalte>`).
- Diagnose: `bindinfo <text>` (Binding + Remapper-/Expect-Kette), `probebind <pfad>`, `probetext [bind|clear]`.
- **Mausklicks oben rechts in der Profil-Kachel kommen nicht an** (FM fÃ¤ngt sie ab) â†’ Bedienelemente unten platzieren.
- **Profil per Plugin Ã¶ffnen geht nicht:** synthetischer Klick auf den Spielernamen (Link im SIText) crasht FM;
  `NavigableLink.OnClickedOrSubmitted` / `m_onClickedOrSubmitted` lÃ¶sen nichts aus. Zum Testen echter Mausklick.
- Code: `plugin/MoneyballSuite/ProfilePanel.cs`, Optik `.mb-profile*`, `.mb-prow*`, `.mb-crit*` in `main.uss`.
- **Gesamtansicht â€žAlle Visualisierungenâ€œ** (`ProfileOverlay.cs`, Optik `.mb-ov*`): Overlay am Dokument-Root mit
  Rollen-Fit aller Rollen, allen 30 Kennzahlen (Balken + goldene Marken = Rollen-Schwellen) und Radar der gewÃ¤hlten Rolle.
- **Eigenes Zeichnen geht:** `generateVisualContent` per `DelegateSupport.ConvertDelegate<Il2CppSystem.Action<MeshGenerationContext>>`
  setzen, Delegat am Leben halten, dann `ctx.painter2D` (`BeginPath/MoveTo/LineTo/ClosePath/Fill(FillRule.NonZero)/Stroke`).
- UI-MaÃŸstab bei 3440Ã—1440: Bildschirm â‰ˆ 2265 Ã— 945 UI-Pixel â†’ Overlay-HÃ¶he knapp halten (Zeilen 22 px), sonst scrollt es.

## Liga-Stufe, Vergleichsbasis, Moneyball-Wert
- **Kempis Stufen** (Elite / Pro / Semi-Pro) legen fest, *welche Ligen* gescoutet werden, nicht eigene Schwellen.
  Zuordnung in `plugin/MoneyballSuite/data/leagues.json` (Vereinsland + Liganame als Regex, deutsche FM27-Namen).
  FM27-Besonderheiten: Ã–sterreichs 1. Liga heiÃŸt â€ž1. Ligaâ€œ, Portugal â€žPremier Leagueâ€œ, RumÃ¤nien â€žRumÃ¤niens First Leagueâ€œ,
  Serbien â€žSuperLeagueâ€œ, MLS â€žMLSâ€œ, Belgiens 2. Liga â€žChallenger Pro Leagueâ€œ (nicht Elite!). PrÃ¼fen mit `mbleagues`.
- **Ligen aller Spieler der Suche:** Sortierbindung einer vorhandenen Spalte kurz umbiegen (`RowData.m_sortBinding`):
  `club-and-division` â†’ `binding.Club.Division.Name`, `position` â†’ `binding.Club.Nation.Name`; Kopf-Klick â†’ FM streamt die Texte.
  Jede Spalte nur einmal pro Lauf (zweiter Klick kehrt nur die Richtung um, ohne neue Bindung). Danach Bindung zurÃ¼cksetzen.
- Link-Texte kommen als `Base64-Block + Name` (Block = Link-Daten, endet mit `Int32-LÃ¤nge + Tooltip-Text`, dazwischen
  Steuerzeichen 0x02/0x01) â†’ `FitFilter.CleanLinkText`. Spieler ohne Verein liefern `SI.Bindable.NullReference`.
- **Vergleichsbasis** (`Basis.cs`, `BasisRunner.cs`): Verteilungen je Kennzahl (Spieler â‰¥ Minuten-Schwelle) â†’ Perzentile.
  Jeder Filterlauf aktualisiert seine Kennzahlen; â€žVergleichsbasis erfassenâ€œ holt alle 29 in 5 BlÃ¶cken (~4 Min.).
  Gespeichert in `BepInEx/config/MoneyballSuite/basis.json`; eigene Stufe in `settings.json`.
- **Profil-Pfade:** `player.Club.Division.Name`, `player.Club.Nation.Name`, `player.Club.Division.Reputation`,
  `player.TransferValueRange.SortValue` (Unter- + Obergrenze, letzte 9 Ziffern = Obergrenze, interne WÃ¤hrung),
  `player.ContextTeamContract.Wage.SortValue` (pro Woche) / `.DisplayValue`, `player.age`,
  `player.fullcontract.EndDate` (`GameDate { Data1 = N }`: Jahr = N >> 17, Tag im Jahr = (N >> 8) & 0x1FF).
- **Moneyball-Wert** 0â€“100 = 100 Ã— Leistung Ã— (1 âˆ’ 0,6 Ã— Kosten) Ã— Alter Ã— Vertrag. Leistung = Fit der besten Rolle
  (mit Basis: Mittel aus Fit und Ã˜-Perzentil ihrer Kriterien); Kosten = 0,7 Ã— log-Transferwert + 0,3 Ã— log-Jahresgehalt;
  Alter â‰¤21 Ã—1,10 â€¦ >31 Ã—0,80; Restlaufzeit â‰¤1 J. Ã—1,10, â‰¤2 J. Ã—1,05. Eigene Gewichtung, nicht aus dem Guide.

## Kaderansicht (Mannschaft â†’ Ãœbersicht)
- Kadertabelle heiÃŸt ebenfalls `#playertable`, nutzt `PlayerTableFactory`, aber die Ansichtssammlung
  `FirstTeamSquadAndYouthTeamSquadCollection` â†’ eigene â€žMoneyballâ€œ-Ansicht wird dort angelegt.
- Kein â€žNur gescoutete Spielerâ€œ-Anker â†’ Rollen-Knopf neben `StreamedTable.m_viewDropdown`.
- Liga-Stufe und Vergleichsbasis nur bei `PlayerSearchResultsViewCollection` (`RoleAmpel.IsSearchTable`).
- `EntryForColumn` wirft bei unbekannten Spalten-IDs (KeyNotFound) â†’ immer in try/catch.
- Ã–sterreichs hÃ¶chste Liga heiÃŸt in FM27 â€žBundesligaâ€œ, die zweite â€ž2. Ligaâ€œ (nicht â€ž1. Ligaâ€œ).

## Offene Fragen
- Eigener Header-Text (Translation-ID â†’ eigener Text?).
- Berechnete Werte: Binding-Pfade fÃ¼r eine PersonReference im Plugin auswerten (SI.Bindable-API), dann Zelltext setzen.
- Dauerhaftigkeit: Spalte bei jedem Spielstart automatisch injizieren und in gespeicherte Ansichten aufnehmen.
- Exakte Felder von `skin.json` (vermutlich `name` + `sheets`), Hotkey fÃ¼r Reload.
- USS-Variablen/Klassen der StandardoberflÃ¤che â†’ Bundles entpacken (UnityPy / AssetRipper).
- Log-Pfad fÃ¼r `[Skins]`-Meldungen.
