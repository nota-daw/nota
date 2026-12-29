# Implementation Plan: Preset panel for device cards

**Branch**: `feat/159-preset-panel` | **Date**: 2026-12-30 | **Spec**: [spec.md](spec.md)

## Summary

One panel, shown in a popup that belongs to the view and not to the card, because a card is rebuilt
after every preset. It talks to a small source interface. Two sources exist: a device in a track's
chain, and a device in a rack chain.

## Technical Context

**Language/Version**: C# / .NET 10, Avalonia. No engine or C ABI change

**Primary Dependencies**: no new ones

**Storage**: favorites go into the existing `browser-library.json`, under keys that start with `preset:`

**Audio-Thread Impact**: none. Presets apply through the calls used today

**Testing**: unit tests for the list; `tests/Nota.ModularUiTest --preset-panel` for the panel and for bringing a sound back; smoke test

## What the code does today

- `BuildCardShell` works out the preset list, the current one and how to apply it. `DeviceCardKit.PresetPicker` and `PresetKey` show it as a menu.
- Applying a preset rebuilds the whole chain, so a popup placed on the header would close.
- The factory catalog has a category for each preset; the card drops it.
- Saved presets are read by the browser only. Their kind is in the file but not in `PresetInfo`.
- A preset tag on the device keeps the values as loaded, which gives the " *" mark.
- The device window and the rack chain windows have their own copies of the list.

## Approach

- **`PresetList`** (Nota.Application): entries, categories with counts, search, the short-list rule, the next entry for the arrow keys. No UI.
- **`IPresetPanelSource`** (Nota.App): the list, the current entry, apply, back, save, and whether the device is still there.
- **`DevicePresets`**: the source for a device in a chain. It takes the preset logic out of `BuildCardShell`; the header's arrows and right-click menu use it too. `DeviceChainView.Window` uses the same class.
- **`ChainPresets`**: the source for rack chain windows, taken out of `RackCardView`.
- **`PresetPanel`**: the popup. Its placement target is the chain view or the device window; the header field gives the place. After each rebuild the view calls `Sync`, which updates the mark or closes the panel when the device is gone.
- **Back**: `IPresetStore.Snapshot` captures the device as saving does, with its tag and the tag's loaded values, just before the first preset is applied. Restoring is one undo step.
- **Own presets**: `PresetInfo` gets the kind and plug-in id. `PresetLibrary` keeps what it read until a file changes, so opening the panel does not parse every file again.

## When "Back to …" is not offered

| Device | Reason |
|---|---|
| Nota Rhythm | a kit replaces the voices' samples, which a preset does not hold |
| Nota Sampler, after a preset that brought its own sample | the earlier sample would have to be loaded again |
| Built-in instruments in rack chains whose sound is more than parameters | there is no capture for them |

## Risks

| Risk | Answer |
|---|---|
| A preset lands on another device after a move or an undo | The source checks the device's identity before applying and on every `Sync` |
| "Back to …" restores only part of a sound | The check compares every parameter and the state of each built-in device |
| Large classes grow past their limits | Logic moves out of `DeviceChainView` and `RackCardView`; both get smaller |

## Constitution Check

Issue nota-daw/nota#1567 exists; the mockup is agreed; no audio-thread, ABI or dependency change;
verification and docs are in the tasks. Pass.
