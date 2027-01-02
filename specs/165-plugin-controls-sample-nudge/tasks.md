# Tasks: Plug-in card sidechain, plug-in format switches and sample nudge

## User Story 1 (#551)

- [x] T001 Make the Sidechain line on the S card a source picker in `DeviceCards/PluginCard.cs`
- [x] T002 Headless check: list, pick, undo, external change, no field without a sidechain input

## User Story 2 (#306)

- [x] T003 `DisabledPluginFormats` in `Settings.cs`; format rules and `FormatsToScan` in `PluginAvailability.cs`
- [x] T004 Scan only the formats that are on in `PluginScan.cs`, retrying failures on the first pass only
- [x] T005 Formats table with switches in `PluginFormatTable.cs`, shown by `PreferencesWindow.PluginManagement.cs`
- [x] T006 Smoke tests for the rules; headless check for the switches

## User Story 3 (#339)

- [x] T007 `ArrangementMoves.SampleStep` and the sample nudge in `ArrangementView.KeyMoves.cs`, the actions in `ClipMoves.cs`
- [x] T008 Four key actions in `KeyActionCatalog.cs`, handled in `MainWindow.Input.cs`
- [x] T009 Smoke test: the rendered sound moves by exactly 1 and 10 samples, also after a tempo change

## Finish

- [x] T010 `CHANGELOG.md`, `FEATURES.md`, user manual
- [x] T011 Full local build and tests, screenshots
