# Knobs, faders and typed values · 054

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/054-values/spec.md) · [Plan](../slices/054-values/plan.md) · [Tasks](../slices/054-values/tasks.md)

A drag on a value control ends exactly once, however it ends. Esc puts the value back where the press found it.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| When a drag starts and ends, and what Esc does to it | ValueGrab (new) | ValueControlChecks |
| What Esc takes back of a drag that recorded automation | DragHistory (new) | ValueControlChecks |
| What a pointer move is worth | Each control, ValueDrag for the horizontal bars | ValueControlChecks, `--minifader-drag` |
| What typed text means and when it is written | ValueText, ValueEntry | ValueEntryTests (smoke), ValueControlChecks |
| Hiding the pointer during a knob drag | PlatformPointerLock, KnobDragTracker | Nota.ModularUiTest, default suite |

## Cases

1. **Typing and dragging agree.** The text a drag leaves on the read-out, typed into another copy of the control,
   gives the same read-out in one gesture.
2. **Esc rolls back.** For each of the twelve controls: the value and the last value told to the owner return to
   the start, the drag ends once, the pointer still down moves nothing, Esc held down goes no further, and the
   next Esc belongs to the window. A volume dropped this way leaves no undo step.

## Defects

70 of 147 checks failed on the base. Later rounds of review added more: 166 now.

A few owners write only on release: the clip tempo, the sampler's slicing, Mosaic's zones and Lilt. They wrote
after a cancel too. The clip tempo turned Warp on, also after a plain click, and Mosaic left an undo step. Mosaic's
number boxes (Fine, Gain, Pan, Root, Seq len, the exclusive groups) had their own drag, which Esc did not reach at
all; `MosaicNumBox` now holds it through `ValueGrab`. These are checked. Per key and Old voice fade use the same box
but sit in a popup that the check does not open. The sampler left nothing behind in the check, and Lilt was changed by reading only: its models need a
runtime that the test machine does not have.

- Esc did nothing during a drag, or cleared a selection while the value kept moving.
- A knob removed under the hand never ended its gesture, so its undo step and automation write stayed open.
- PanKnob, DragNumber and ValueBar dragged with the right button. A right press during a left drag opened a
  second gesture that nothing closed.
- ValueBar read its default before it was set, so its menu could not reset it.

Found in review, each with a check that failed before its fix:

- Esc left the automation a drag had recorded in the lane. The drag is one undo group now while automation is
  recorded, and Esc takes the group back.
- Esc then took back every other edit made during the drag as well. When there was one, Esc now puts back only
  the lane the drag wrote and leaves the rest, a controller's recording included.
- Esc moved a pan that started inside the centre detent to the centre.
- Esc let go over another app made the next press of Esc do nothing.

## Kept as it is

- While a take is recorded, Esc puts the value back and the lane keeps what the drag wrote, as part of the take.
- CurveCell shows a preview and writes on release. It drops the preview when the capture is lost, and the clip
  editors already send it Esc.
- Each control keeps its own travel, detent and rounding.
- Graph handles have their own drags. They belong to packages 055–059.
