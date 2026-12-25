# Hardware control events · 050

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/050-controllers/spec.md) · [Plan](../slices/050-controllers/plan.md) · [Tasks](../slices/050-controllers/tasks.md)

An event reaches one destination, and a button that is down lets go once, also when it goes away.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Who gets an event: MIDI Learn, a pin, then the profile's role | ControllerService.DrainSurface | ControllerHoldChecks |
| Which buttons are down and what they pressed | HeldButtons (new) | ControllersTests, ControllerHoldChecks |
| What a target does with a value, a press or a release | ControlApplier | ControllerHoldChecks, ControllerStrokeTests |
| Which mappings exist, and binding a new one | MidiLearnService | ControllerHoldChecks |
| Faders held by touch | ProtocolSurface.EndTouches | ControllerTests |
| Which role a control has and what it does | RoleRouter | ControllerTests |

HeldButtons replaces a flag on each mapping and a table on each controller. ControllerHoldChecks
(`--controller-holds`) is a new route in the three build scripts. It drives the real services on an engine
with a test MIDI port.

## Cases

1. **Learn, pin, role.** One control with a role is pressed with nothing else, with a pin and with a mapping.
   Each press reaches one destination. The press that is learned only binds.
2. **Disconnect.** Unplugging releases the clip, a late release does nothing, and the first press after the
   controller is back counts.

## Defects

14 of 21 cases failed on the base, one of them only because the call it needs did not exist.

- A pinned button never sent its release, so a Gate clip played on.
- Unplugging the controller or gamepad, removing or clearing a mapping, learning its clip on another
  control or inverting it left the clip playing. So did switching the controller off, giving the control
  another pin, or starting to learn while a pinned button was down.
- After such an end the next press of that button did nothing.

## Kept as it is

- A mapping does not store which MIDI input it hears. When an input leaves, every learned MIDI button lets
  go, also one on another controller. If that button is a CC still above half, its next value presses again.
- Opening another project forgets the buttons without releasing them, because the targets are gone.
- The overlays redraw on a timer only while they have something to show. The windows for setup, mapping and
  MIDI ports were read and not changed.
