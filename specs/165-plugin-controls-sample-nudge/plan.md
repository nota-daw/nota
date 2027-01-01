# Implementation Plan: Plug-in card sidechain, plug-in format switches and sample nudge

**Branch**: `feat/0652-small-batch` | **Date**: 2027-01-01 | **Spec**: [spec.md](spec.md)

## Summary

All three extend code that exists: the shared source picker, the plug-in availability rules and the block nudge.
The work is managed C# only. The engine already scans one format, sets a sidechain key and maps beats to seconds.

## Design

**S card (#551).** `PluginCard.SidechainLine` builds a `SidechainSourcePicker`, as
`DeviceParamControls.SidechainSelector` does for L, and syncs it from the card's device refresher. Both sizes set the
source through `Track.SetRoutingSidechain`, the undoable edit Modular uses; `SetAudioEffectSidechainKey` records no undo.

**Formats (#306).** `AppSettings.DisabledPluginFormats` holds the format ids that are off, so a format added later
starts on. `PluginAvailability` is the one place that decides what may be added; every list, drop, recent entry and
MCP tool already asks it. It gains the format check and `FormatsToScan()`.

- `null` from `FormatsToScan()` means every format, and keeps today's single scan.
- Otherwise `PluginScan` scans the formats one after another. Only the first pass may retry failures: the engine
  clears the whole failure list on a retry, so later passes would drop the failures the first ones just found.
- Store installs keep their own folder scan, whatever the switches say.

**Nudge (#339).** `ArrangementMoves.SampleStep` converts samples to beats through the tempo map at the earliest
selected clip. The rest is the existing nudge: one block move, clamped at the song start, one undo step.

## Constitution Check

| Principle | Result |
|---|---|
| I. Real-time safety | No audio-thread code changes. |
| II. Boundary | No C ABI change. |
| IV. Verification | Smoke and headless UI tests for each story. |
| V. One logical change | Three small issues in one pull request, batched at the maintainer's request. |
| VII. Mockup and spec first | Mockup agreed before this spec. |

## Source Code

```text
src/managed/Nota.App/DeviceCards/PluginCard.cs, DeviceParamControls.cs
src/managed/Nota.App/PluginFormatTable.cs, PreferencesWindow.PluginManagement.cs, PreferencesWindow.Plugins.cs, PluginScan.cs
src/managed/Nota.App/ArrangementView.KeyMoves.cs, ClipMoves.cs, MainWindow.Input.cs
src/managed/Nota.Application/PluginAvailability.cs, Settings.cs
src/managed/Nota.Application/Editing/ArrangementMoves.cs, Input/KeyActionCatalog.cs
tests/Nota.SmokeTest, tests/Nota.ModularUiTest
```
