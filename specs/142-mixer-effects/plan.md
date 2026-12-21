# Implementation Plan: Mixer Devices Section on Strips

**Branch**: `142-mixer-effects` | **Date**: 2026-12-21 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/142-mixer-effects/spec.md` (GitHub issue
nota-daw/nota#478). The spec was clarified on 2026-12-21: the section lists the whole chain
(MIDI effects, instrument, audio effects), the instrument row is name-only, compact strips
show the first audio effect, and opening a device is a double-click on the row.

## Summary

Add a **Devices** section to every non-master Mixer strip (regular, compact, docked and
pop-out — one `MixerView` instance is reparented between them), between the pan control and
the fader. Each row is a device in signal-flow order with its name and, for MIDI and audio
effects, a `ToggleSwitch` bound to the device's existing bypass state; the instrument row is
name-only. The section has a fixed height (3 rows + pinned "Add device" slot), scrolls
inside the strip, auto-hides first when the Mixer is short, and has a footer toggle like
Sends and I/O. Double-clicking a row opens a plug-in editor or the Devices panel with the
built-in selected. **UI-only**: no native code, no C ABI change, no new `Nota.Engine`
surface — every read/write already exists.

## Technical Context

**Language/Version**: C# / .NET 10, Avalonia 12 (app: `src/managed/Nota.App`), engine
accessed only through `Nota.Engine` (`src/managed/Nota.Engine`).

**Primary Dependencies**: Avalonia controls; existing app controls `ToggleSwitch` /
`SwitchTrack` (`Controls/`), `DeviceChainView` (Devices panel), `MainWindow.ShowDevices`;
localisation via `Nota.Application.Localization.Loc` + `en.json`.

**Storage**: none. The section is a pure view of live engine state; bypass state is already
persisted with the project by the engine.

**Testing**: headless UI checks in `tests/Nota.ModularUiTest` (Avalonia.Headless `Exe`,
`net10.0`) — the same harness as `AppearanceChecks` / `DetailSelectionChecks`; plus
`scripts/build.sh` (build + smoke test) as the gate. No `Nota.SmokeTest` change: no engine
behaviour changes.

**Target Platform**: macOS / Windows / Linux desktop, docked Mixer and pop-out `MixerWindow`.

**Project Type**: desktop application (managed presentation layer only).

**Performance Goals**: no per-tick allocation in the UI clock — `FollowStrips` runs every
tick; device rows are read once per tick and only repainted when a row's name/bypass
actually changes (mirror the existing `if (Math.Abs(...) > 1e-3)` guards).

**Constraints**:
- Strip section heights are fixed constants in `StripMetrics` (`MixerView.cs`) — the
  section adds one height (`DevicesH`), regular 84 px (3×18 rows + 18 px slot + 6 px
  padding, per the mockup's `effects()`), compact 14 px.
- `FitHeight` (specs/054) must hide Devices *before* I/O and Sends; the section list is
  bounded so the fader never moves while scrolling.
- Bypass writes go through the same engine calls as the device chain's power button
  (`DeviceChainView.Shell.cs` `BuildCardShell`): MIDI →
  `SetMidiEffectBypassed(di, …)`, audio → `SetAudioEffectBypassed(di, …)`. Writes are
  plain engine calls — the power button does no extra history bookkeeping; undo follows
  from the engine's existing bypass history (verify in T008, do not invent a gesture).
- The `MixerView` is reparented between docked and floating hosts: all state lives in the
  view, and the open-device event must be raised through the existing host wiring
  (`MainWindow.Mixer.cs`), never through a view-local window lookup.

**Scale/Scope**: one new partial file (`MixerView.Devices.cs`), edits to `MixerView.cs`,
`MixerView.Compact.cs`, `MainWindow.Mixer.cs`, `en.json`, plus tests. The existing
`specs/142-mixer-effects/mockups/` HTML is updated to match the clarified spec at the end.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- **0. Issue First** — issue #478 is open and referenced in the spec; work stays inside its
  scope (MIDI/instrument rows and double-click were approved by the user in clarify).
- **I. Real-Time Audio Safety** — no audio-thread code touched; bypass writes are the same
  engine calls the device chain already makes from the UI thread.
- **II. Boundary Discipline** — no native/C ABI change; no JUCE; `Nota.Engine` only.
- **III. Licensing Hygiene** — new files carry the two-line AGPL SPDX header; no new
  dependency.
- **IV. Verification Gate** — headless UI checks + `scripts/build.sh` (see quickstart.md);
  user-visible change gets a `CHANGELOG.md` `[Unreleased]` entry and `FEATURES.md` /
  docs sync per the project skills.

**Post-design re-check**: unchanged — the design introduces no native, dependency or
audio-thread surface.

## Project Structure

### Documentation (this feature)

```text
specs/142-mixer-effects/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── spec.md              # /speckit-specify output (clarified 2026-12-21)
├── checklists/requirements.md
├── mockups/             # pre-existing design mockup (updated at the end, T-last)
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

No `contracts/` directory: the feature exposes no external interface (no new C ABI, MCP
tool, CLI or saved format). The internal contract between `MixerView` and `MainWindow` is a
single new event, documented in research.md.

### Source Code (repository root)

```text
src/managed/Nota.App/
├── MixerView.cs            # StripMetrics.DevicesH, DevicesH, _devicesVisible/_devicesAuto/
│                           # _devicesPinned, DevicesShown, FitHeight order, footer toggle,
│                           # Refresh clearing, FollowDevices tick, StripSync.Devices
├── MixerView.Compact.cs    # CompactDevicesRow after CompactPanRow
├── MixerView.Devices.cs    # NEW: row model + Devices section (regular + compact),
│                           # switch/dim sync, double-click, "Add device" slot
├── MainWindow.Mixer.cs     # wire MixerView.DevicePicked → ShowDevices / OpenPluginEditor
└── (no other files)

src/managed/Nota.Application/Localization/
└── en.json                 # common.devices, mixer.add_device, mixer.devices_tip (as needed)

tests/Nota.ModularUiTest/
└── MixerDevicesChecks.cs   # NEW: headless checks for US1/US2/US3/US5
```

## Phases

### Phase 0: Outline & Research → `research.md`

Resolves: the device-row model (identity vs index), the instrument-bypass discrepancy
found during planning (the engine *does* expose instrument bypass via index `-1`, but the
clarified spec keeps the instrument name-only — recorded as a deferred decision, not
reopened), the `FitHeight` hide-order mechanics, the sync point, and the open-device path
from a reparented view.

### Phase 1: Design & Contracts → `data-model.md`, `quickstart.md`

`data-model.md` describes the in-memory row model (`StripDeviceRow` + `StripDeviceSection`)
and the visibility state machine shared with Sends/I/O. `quickstart.md` is the manual +
headless verification walkthrough (build, open Mixer, flip switches, scroll, compact,
short Mixer, double-click).

### Phase 2: Tasks → `tasks.md` (/speckit-tasks)

## Complexity Tracking

No constitution violations to justify. One deliberate divergence from the first reading of
the engine: the instrument row stays name-only even though `SetAudioEffectBypassed(-1, …)`
exists (used by the device chain and `GlobalDeviceAccess`) — the clarify decision (2026-12-21)
was taken when the engine was believed to lack instrument bypass; keeping the spec's
decision preserves the "no switch on the instrument" acceptance criteria and keeps the
feature view-only. Reopening it is a spec change, not an implementation detail.
