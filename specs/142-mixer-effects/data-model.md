# Data Model: Mixer Devices Section on Strips

**Date**: 2026-12-21 · **Spec**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

There is no persisted data. Everything below is in-memory view state in `MixerView`
(`src/managed/Nota.App`), rebuilt from the engine on `Refresh()` and reconciled every UI
tick by `FollowDevices()`.

## StripDeviceRow

One device on one track, as shown in a strip's Devices section.

| Field | Type | Notes |
|---|---|---|
| `TrackId` | `int` | Owning track. |
| `Kind` | `StripDeviceKind` | `Midi`, `Instrument`, `Audio`. |
| `Index` | `int` | Chain position at build time (`-1` for the instrument). Re-resolved by identity on sync. |
| `Identity` | `long` | `MidiEffectId` / `AudioEffect.Id`; instrument: `InstrumentId` (0 for plug-ins — plug-ins are distinguished by `IsPlugin`). |
| `Name` | `string` | Last-read display name (`GetMidiEffectName`, `GetAudioEffectName`). |
| `IsPlugin` | `bool` | Plug-in id non-empty (`GetMidiEffectPluginId` / `GetAudioEffectPluginId` / `InstrumentPluginId`). Drives double-click routing. |
| `HasSwitch` | `bool` | `Kind != Instrument` (clarified: instrument row is name-only). |
| `Bypassed` | `bool?` | Last-read bypass state; `null` when `!HasSwitch`. |
| `NameText` | `TextBlock` | The row's name label (ellipsised, `TextTrimming.CharacterEllipsis`). |
| `Switch` | `ToggleSwitch?` | `null` when `!HasSwitch`. |

**Ordering**: signal-flow order — all MIDI rows (chain order), then the instrument row
(if the track has an instrument), then audio rows (chain order). Mirrors
`DeviceChainView.Rebuild`.

**Signature**: `(Kind, Identity, Index, IsPlugin, Name, Bypassed)` per row, joined in
order. `FollowDevices` rebuilds the section iff the signature differs; otherwise it only
repaints rows whose `Bypassed` changed. A row whose device was removed under the user's
flip fails the availability re-read and the flip is a no-op.

## StripDeviceSection

The Devices section of one strip (regular or compact).

| Field | Type | Notes |
|---|---|---|
| `TrackId` | `int` | Owning track. |
| `Compact` | `bool` | Compact form: one 14 px row (first audio effect or dashed slot), no scroll. |
| `Rows` | `List<StripDeviceRow>` | Regular form only; compact keeps a single row. |
| `Body` | `Control` | The control added to the strip's `StackPanel` (registered in `_devicesSections`). |
| `AddSlot` | `Border` | Pinned dashed "Add device" slot (regular) / dashed empty slot (compact). Click → `DevicePicked` add sentinel. |

**Visibility**: governed by `DevicesShown` (below), not by the section itself. The regular
`Body` is a `Border` of fixed height `DevicesH` (84) containing a `ScrollViewer` (3 rows
visible) above the pinned `AddSlot`. The compact `Body` is a 14 px `Border`; when the
footer toggle is off it stays visible as an empty slot (FR-010), when the section is
auto-hidden it hides with the others.

## Devices visibility state (MixerView, shared by all strips)

Mirrors the existing Sends/I/O state machine exactly:

| Field | Meaning |
|---|---|
| `_devicesVisible` | Footer toggle: show when it fits (default `true`). |
| `_devicesAuto` | Hidden for lack of height (set by `FitHeight`). |
| `_devicesPinned` | Shown anyway by the user; the strip row scrolls vertically. |
| `DevicesShown` | `_devicesVisible && (!_devicesAuto \|\| _devicesPinned)`. |

`FitHeight` hides in the order: Devices → I/O → Sends, then the fader shortens to
`FaderMin`. `NaturalContentHeight` includes `DevicesH`; `MinContentHeight` does not.

## DevicePicked event

`MixerView` → `MainWindow`:

```text
public event Action<DeviceAddress>? DevicePicked
```

- `DeviceAddress` = the existing type (`TrackId`, `FocusSection`, `Index`, path) used by
  `DeviceChainView.SelectAddress`.
- Plug-in row: host calls `Devices.OpenPluginEditor(index)` (`-1` for the instrument).
- Built-in row: host calls `ShowDevices(trackId)` then `_deviceChain.SelectAddress(address)`.
- Add slot: sentinel — host calls `ShowDevices(trackId)` only.

Single clicks on rows do nothing; only `PointerPressed` double-clicks outside the switch
raise the event (the switch marks its own press handled).
