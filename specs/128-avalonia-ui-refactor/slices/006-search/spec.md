# Publish only the current sample search

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 006 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P2

I want the sample list and label to describe the most recent search.

## Acceptance scenarios

1. Given A then B, when B completes before A, then B owns the rows, reference and status even if A returns no hits.
2. Given a first pending search without an anchor, when the model receives ClearSimilar directly, then the folder list stays visible after completion. This is a model test only. In the desktop app clear an existing anchor while its replacement is pending. Keep the current UI.
3. Given the latest search returns no hits, when it completes, then only that search may show the existing empty-result feedback.
4. Given a pending search, when a replacement sample tree is applied or a sample is successfully revealed, then the new context survives a late result or error. A failed reveal leaves the pending request intact.
5. A failed obsolete request or completion after disposal never publishes status. An active failure uses the recorded application behavior.

## Functional requirements

- **FR-001** — Publish only the current sample search. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. The first clear is a model operation. No new cancel affordance is requested.

## Success criteria

- **SC-001** — Each of the 5 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-002, FR-007, FR-010 / SC-002, SC-009. The local cases define this change. Other packages remain outside its acceptance scope.
