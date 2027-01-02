# Contract: UI

The look is set by [mockup.html](../mockup.html). No control is added, moved or removed.

## Send controls

| Surface | Control |
|---|---|
| Arrangement header, Large | Value bar |
| Mixer, both layouts | Value bar |
| Session mixer | Value bar |
| Sends card | Knob |
| Modular route inspector | Slider: undo, recording and override; no dot, as it has none for Main |

Each of them:

- opens the undo gesture, then the automation write, on press; closes them in reverse on release;
- makes a typed value or a reset one step;
- follows the live level, except while it is being dragged;
- ends its gesture if it is removed from the screen or its return is deleted;
- never writes to a return other than the one it was built for.

The first four surfaces also show the automation dot and the right-click items: Show automation, Re-enable automation
(while overridden), Reset to default, Delete automation (while the lane has points).

## Target menu of a lane

- One entry per return right after Pan, in return order: "Send A · Reverb".
- Sends with points are also in the list at the top.
- None on returns and the master, except a return's existing lane (research R9).
- A lane whose return is deleted shows Volume.
- Drawing a lane that would close an audio loop leaves it as it was and shows the message Modular uses for a loop
  (`modular.global_audio_cycle`).

## Text

Existing strings are reused where they fit. A new one is added in every language the app ships and follows the
sentence-case rule.
