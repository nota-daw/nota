# 026 · Share chain insertion rules across paste, palette and drop

Base 8be97d66a, implementation ea60c2ac8. macOS 26.6.2 arm64, Apple M4 Max, .NET 10.0.100.

Clipboard paste and PaletteInsert each calculated the next gap. The drop handler
chose insertion or replacement while drawing the pointer hint.

- SC-001 · DeviceChainTests.SelectionAndDropShareTheSameGap checks mixed selections,
  the last card in a section and the append sentinel. DropKeepsQuarterBoundaries
  covers both inclusive replacement edges. PaletteTests compares the actual chains
  and checks one Undo for a drop and a palette edit. Rejecting a missing track
  between the palette insertion and Undo must leave the same history entry on top.
- SC-002 · ChainInsertion owns gap arithmetic and card hit rules. DeviceChainView
  keeps geometry, hints, drag capture, card state and selection. MainWindow.Dnd
  already routes drops through DeviceInsertService.Insert, as does the palette.
  Retain its group, native clipboard operations, plugin setup and move handling.
  MIDI, instrument, fold, floating editor and XL views retain their own UI state.
  GlobalDeviceAccess and DeviceSelection keep their existing access and ordering roles.

The existing --palette integration suite passed on the base. Extend its fixture
in place so real history and routing remain covered. No engine edits.

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50819627466) passed on Linux. At review time the remaining jobs were Windows in progress, macOS in progress.

The local arm64 build passed native, unit and headless tests. Render-pool timing exceeded the local budget in the full smoke run. The universal base build failed in FLAC NEON for x86_64. Concurrent builds also exceeded the Fusion timing budget. No timing limits changed.

The changed-file architecture check passed. No duplicate inline runner scenario
was removed. Source headers checked. No new dependencies, user-facing changes,
saved data, native engine or ABI changes.
