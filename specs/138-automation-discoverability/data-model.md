<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Data model: spec 138

## AutomationAddress (app, new)

What one control or lane automates. Built from a control's `MidiTarget` ([research R4](research.md#r4-one-way-to-know-what-a-control-automates-its-midi-learn-binding))
or from a lane's engine info.

| Field | Meaning |
|-------|---------|
| `TrackId` | engine track id (track, return or master) |
| `Target` | `AutomationTarget`: Volume, Pan, Send, DeviceParameter, MidiEffectParameter, PluginParameter, MidiController, Tempo |
| `DeviceIndex` | device / send bus / rack address (rack encodings as in `MidiTarget`) |
| `ParamIndex` | parameter index (−1 when not used) |
| `ParamId` | plug-in parameter id ("" otherwise) |
| `Chain`, `Slot` | rack chain path (−1 when not in a rack) |

Rules: two addresses are equal when they resolve to the same engine lane
(`FindAutoLane` semantics: a plug-in parameter compares by `ParamId`). A `MidiTarget` with no
automation equivalent (mute, solo, transport, session launch, user tool) maps to none.

## Lane view state (per track, saved)

`TrackVM.ShowsAutomation` + the shown `AutomationAddress` (today's `_autoTargets` entry).

Saved as `TrackDto.AutomationView` (and the same on returns and the master):

```json
"automationView": { "shown": true, "target": 3, "device": 1, "param": 4, "paramId": "", "chain": -1, "slot": -1 }
```

- Absent → hidden, target picked as today (first lane with points, else Volume).
- A target that no longer resolves on load (device gone) falls back to Volume.
- Project format version +1; older files load unchanged; older Nota ignores the field.

## Override state (engine, existing list, newly exposed)

`OverrideTarget { trackId, laneIndex }` in `EngineRuntime::overrides_`.

| Transition | Cause |
|-----------|-------|
| following → overridden | gesture begins with Record off on a lane with points |
| overridden → following | `reenable all`, `reenable lane` (new), recording that lane |
| entry removed | lane removed (fixed, research R2), rack ungroup / remove (existing), project load |
| index shifted down | an earlier lane on the same track removed (fixed, R2) |

## Control marker state (app, derived, not saved)

`AutomationState` on a bound control: `None` (no lane with points), `Automated` (lane with
points, following), `Overridden` (lane in the override list). Derived from lanes + override
list; never stored.
