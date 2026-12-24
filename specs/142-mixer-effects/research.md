# Research: Mixer Devices Section on Strips

**Date**: 2026-12-21 · **Spec**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

All findings are from the current codebase (`develop`); file/line references are to the
state at planning time. No external research was needed — every mechanism already exists.

## Decision: Row model keyed by device identity, rebuilt on structural change

**Decision**: A `StripDeviceRow` holds `TrackId`, `DeviceKind` (Midi / Instrument / Audio),
`Index` (chain position at build time), a stable identity (`MidiEffectId` /
`AudioEffect.Id` / instrument id), the last-read name and bypass state, and the live
controls (name `TextBlock`, `ToggleSwitch?`). `StripDeviceSection` owns the ordered row
list and a `ScrollViewer` whose content is a `StackPanel` of rows; the "Add device" slot is
a separate pinned control below the scroller.

**Rationale**: Reordering the chain reorders the rows (FR-013) and identity survives index
shifts, mirroring `AudioEffect.TryGetIndex` (identity → current index). `Refresh()` already
rebuilds all strips when the track count / project generation / shape changes; a chain edit
that does not change those is picked up by the per-tick sync (see below), which rebuilds
*only the affected section* when the row signature changes.

**Alternatives considered**:
- Rebuild the section on every tick — rejected: allocations and control churn every UI
  tick, against the `FollowStrips` zero-alloc discipline.
- Key rows by index only — rejected: a reorder would flip switches onto the wrong device.

## Decision: Per-tick sync in `UpdateMeters` via `FollowDevices`, not polling

**Decision**: `MixerView.UpdateMeters()` (already called on the UI clock) calls a new
`FollowDevices()` after `FollowStrips()`. For each visible strip's section it reads the
chain once, compares a cheap signature (counts + identities + bypass flags), and either
repaints changed rows or rebuilds the section on a signature mismatch.

**Rationale**: This is exactly how sends already follow the Devices panel / Session mixer /
automation (the `_sendFaders` loop in `UpdateMeters`), and how `FollowStrips` follows
M/S/Arm. Undo/redo of added, removed or moved devices, MCP `set_device_bypass`, controllers and project load therefore land
without a `Refresh()` (FR-002, FR-013). Folded (invisible) strips are skipped, as
`FollowStrips` does, and catch up on the first tick after being shown.

**Alternatives considered**:
- Hook `DeviceChainView.Changed` — rejected: bypass can change without the panel open
  (MCP, controller), and the Mixer must stay authoritative.

## Decision: Bypass writes reuse the power-button calls verbatim

**Decision**: Switch flip → `SetMidiEffectBypassed(di, …)` for MIDI rows,
`SetAudioEffectBypassed(di, …)` for audio rows — the same calls `BuildCardShell`'s power
switch makes (`DeviceChainView.Shell.cs`). No `MixGesture`, no extra history bookkeeping.
After a flip, repaint the row immediately (optimistic) and let the tick reconcile.

**Rationale**: The device chain's power button is the reference implementation of this
state; sharing the call is what guarantees the two views cannot disagree (FR-002). A
removed-under-the-flip device is guarded by re-reading availability before writing
(`_tracks.FindById(id)` / index bounds), turning the flip into a no-op (edge case).

**Alternatives considered**:
- A `MixGesture` undo wrapper like pan/volume — rejected: pan/volume write continuous
  values through `Mixer`; bypass is a discrete engine-side state with its own history, as
  the power button demonstrates.

## Decision: Instrument row is name-only (spec decision stands)

**Decision**: The instrument row shows the name only (`GetAudioEffectName(-1)`, the same
call the instrument card uses), no switch, never dimmed.

**Rationale**: Clarified 2026-12-21 (Q1, answer A) on the premise that the engine exposes
no instrument bypass. Planning found the premise wrong: `IsAudioEffectBypassed(-1)` /
`SetAudioEffectBypassed(-1, …)` exist and the device chain's instrument power switch uses
them. The decision is kept anyway: the acceptance criteria and the spec were written
against it, and silently adding a switch would change the spec's contract. Reopening is a
spec change — recorded in plan.md's Complexity Tracking, not implemented here.

## Decision: Height adaptation adds Devices first in `FitHeight`

**Decision**: Add `Devices` to `StripMetrics` (regular 84, compact 14) and `DevicesH`.
`FitHeight` computes `devicesFits` with the same shape as `ioFits`/`sendsFits` and hides
Devices before I/O and Sends (FR-009). `_devicesVisible/_devicesAuto/_devicesPinned`
mirror the Sends/I/O fields; `DevicesShown => _devicesVisible && (!_devicesAuto ||
_devicesPinned)`; the pinned-but-auto case joins the vertical-scroll condition.
`NaturalContentHeight` gains `DevicesH`; `MinContentHeight` does not (the section is
always hideable).

**Rationale**: The existing `FitHeight` is a small, well-tested state machine; extending it
with one more section in the established order is the lowest-risk shape. Compact strips
lose the row on every strip at once, the master's blank included (FR-010), exactly like
their sends slot, so the meters stay level either way.

**Alternatives considered**:
- Folding Devices height into `FaderPad` — rejected: it would hide the section silently
  instead of auto-hiding it with a repainted footer toggle.

## Decision: Double-click opens via a new `DevicePicked` event on `MixerView`

**Decision**: `MixerView` raises `public event Action<DeviceAddress>? DevicePicked`
(address = track id, `FocusSection`, chain index — the same type `DeviceChainView.
SelectAddress` already consumes). `MainWindow.Mixer.cs` subscribes once: for a plug-in
(`InstrumentPluginId` / `GetAudioEffectPluginId` non-empty) it calls
`Devices.OpenPluginEditor(index)` (the `MainWindow.Dnd.cs` pattern); for a built-in it
calls `ShowDevices(trackId)` then `_deviceChain.SelectAddress(address)` (the
`MainWindow.Controllers.cs` "Show device" pattern). The "Add device" slot raises
`DevicePicked` with a dedicated `Add` sentinel handled as `ShowDevices(trackId)` only.

**Rationale**: The view is reparented between docked and floating hosts and owns no window
reference, so the open action must leave the view through an event — the same pattern as
`TrackPicked` (#538). `SelectAddress` already scrolls the selected card into view.

**Alternatives considered**:
- Calling `ShowDevices` from the view via `App.Services` — rejected: mixes composition
  roots into the view; the event keeps `MixerView` a pure control.

## Decision: Switch is `ToggleSwitch` (non-shell), dimming via name foreground

**Decision**: Rows use `ToggleSwitch` (wraps `SwitchTrack`, 18×10, orange when on) — the
same control the device cards use. A bypassed row dims only its name
(`NotaPalette.TextDisabled`) and sets `IsOn = false`; the switch itself is never `shell`
(the shell variant paints grey, not accent — FR-003 wants accent for "live" state).

**Rationale**: `SwitchTrack` already encodes on/off by colour *and* position; `ToggleSwitch`
adds the self-flip + `Changed` event and marks the press handled so the strip's
`TrackPicked` bubble handler does not also fire. The row background stays neutral (hover
only), matching the mockup's `.fxrow:hover`.

## Decision: Localisation adds two keys only

**Decision**: `common.devices` ("Devices") for the footer toggle and `mixer.add_device`
("Add device") for the slot, in `en.json` only — Russian is not maintained as a separate
file in this repo (only `en.json` + `Loc.cs` exist; missing translations fall back to
English per `Loc.cs`).

**Rationale**: The footer toggle label must match `main.devices` ("Devices") exactly, so
reuse that string via `Loc.T("main.devices")` instead of adding a duplicate; only the slot
label is new.

## Decision: Tests are headless UI checks, not engine tests

**Decision**: New `tests/Nota.ModularUiTest/MixerDevicesChecks.cs`, following
`AppearanceChecks` / `DetailSelectionChecks` (headless `MainWindow`, real engine).
`Nota.SmokeTest` is untouched — no engine behaviour changes (SC-005).

**Rationale**: The feature is presentation-only; its risks (row order, dimming, scroll,
height fit, double-click routing) are all observable in the headless harness.
