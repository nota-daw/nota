# Preserve routing and meter lifetimes

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 048 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to monitor the correct channel when I move the mixer to another window.

## Acceptance scenarios

1. Cue and send changes update the intended track in either host.
2. Hidden meters stop redundant work. Reattachment creates one active listener.

## Functional requirements

- **FR-001** — Preserve routing and meter lifetimes. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. Compare docked, detached, hidden and restored meters in matched stopped and playing runs before accepting the change.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011, SC-005. The local cases define this change. Other packages remain outside its acceptance scope.
