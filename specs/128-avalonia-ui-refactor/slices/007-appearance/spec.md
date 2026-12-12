# Keep Appearance preferences synchronized

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 007 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P2

I want Preferences to reflect my menu choices while the window is open.

## Acceptance scenarios

1. Given saved choices, when opening or reselecting them, then no write occurs. A different choice saves once and survives reopening.
2. Given Appearance is open on Windows or Linux, when menu visibility changes from View, then its selector updates once with no extra save. On macOS the in-window menu selector remains absent.

## Functional requirements

- **FR-001** — Keep Appearance preferences synchronized. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-003 / SC-003. The local cases define this change. Other packages remain outside its acceptance scope.
