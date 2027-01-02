# Messages for the Controller screen

Additions to the Nota Remote protocol. The rest is as in [`specs/114`](../../114-remote-led-display/contracts/remote-led.md).

## Phone to Nota

| Message | Meaning |
|---|---|
| `{t:'sub', s:'Controller', i, id}` | The screen is shown. Nota sends `mac` and `led` as for Macros, `lit` as for Keys, and the wheel position. |
| `{t:'mac', i, v, ph, id, di, pg}` | As before, but each `i` is a touch of its own: several may be held. `ph` 1 press, 0 move, 2 release. |
| `{t:'wheel', k, v, ph, id}` | `k`: `bend` (−1…1, rest 0), `mod` (0…1) or `sus` (0 or 1). `ph` as above. `id` is the track it is for; Nota ignores a message for another track than the phone's. Allowed with play-only access, like notes. |

## Nota to phone

| Message | Meaning |
|---|---|
| `mac.mod` | Only on Controller: the track's modulation, 0…1. The phone shows it while its own wheel is not held. |

## When Nota lets go

- A knob: its release, a change of screen, or a new project. A pad's page is free once the phone holds no knob.
- Bend and Sustain: their release, another track, another screen, `panic`, silence, or the end of the connection. Each goes to the track it was played on.
