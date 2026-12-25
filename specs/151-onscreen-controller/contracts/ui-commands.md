# Contract: commands and controls

## Commands

| Id | Label | Default key | Does |
|---|---|---|---|
| `view.controller` | Controller | none | Shows or hides it in its remembered place |
| `view.controllerFloat` | Controller in its own window | none | Docked ↔ window; hidden: only where it opens next |

Both are in **View**, next to the Mixer's, and in the command palette. The toolbar gets a
**Controller** button after **Mixer**; it reads as on while the controller is on screen, and goes to
the toolbar's overflow menu when the bar is too narrow.

No existing command or key changes.

## Where notes go

| Input | Controller hidden | Controller shown |
|---|---|---|
| Computer keyboard, any Nota window | Armed tracks | The controller's track |
| Computer keyboard, a text field has focus | Types text | Types text |
| Mouse or touch on the surface | n/a | The controller's track |
| Gamepad, hardware keyboards, phones | As today | As today |

## Accessible names

Each control's name says what it does and, for a value, the value: "Cutoff, 1.2 kHz", "Next track",
"Octave up". The display is an image named after the device and page. Arrow keys move between keys of
the surface, Space or Enter plays the focused one. On a focused knob or wheel the arrows change the
value, with Shift in fine steps, and Delete brings the default back; the pitch wheel springs back when
the arrow is let go.
