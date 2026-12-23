<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Data model: advanced envelope editing

Nothing here is saved. The stored `AutomationPoint(Beat, Value, Curve)` does not change.

| Type | Fields | Rules |
|---|---|---|
| `EnvelopeItem` | `Point`, `Selected` | In time order. A point past the clip's end is never selected |
| `EnvelopeBounds` | `ClipBeats`, `Min`, `Max` | Volume and Velocity 0…1, Pan −1…1 |
| `EnvelopeMove` | `Items`, `AtLimit` | Same number of points; group differences unchanged; `AtLimit` when less than asked was done |
| `EnvelopeSpan` | `Count`, `First`, `Last`, `Low`, `High` | Of the selected points |
| Time range (US4) | `Start`, `End` | `Start < End`, inside the clip. Exclusive with a free selection |
| Copied points (US5) | normalised points, length, source kind | Until the next envelope copy or the end of the session |

**Gesture**: none → press → (3 px) → dragging → released (one undo step, or none if nothing
changed) or cancelled (Esc, lost pointer, a foreign edit: everything as before the press).

**Selection ends** when the target, the mode or the clip changes, on Esc, or on a click on empty space.
