# Show scripts through a presentation model

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 067 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to write, run and allow scripts as before while the panel only draws what a tested model decides.

## Acceptance scenarios

1. Typed text is saved when another item opens, before a run and before the project is saved. A taken tool name keeps it unsaved and the run doesn't start.
2. A run is one undo step. A failed run says where and marks its line. Run stops a script that is running.
3. A new draft shows at once, unless something is typed. It can be compared, allowed or discarded.
4. Scripts and devices that came with a project are allowed together, after a yes. Kept off, the bar returns for the next project.

## Functional requirements

- **FR-001**: The open item, its unsaved text, drafts, runs and what waits to be allowed live in one model without Avalonia types.
- **FR-002**: The panel, the tool inspector, the Patch editor and the review window reach scripts through one port in Nota.Application, implemented in Nota.Scripting.
- **FR-003**: Texts, the order of the list, keys and saved files stay the same.

## Success criteria

- **SC-001**: None of the package's entries is left in the architecture baseline. The panel is below the file limit.
- **SC-002**: Each scenario has a check with an observed result.
