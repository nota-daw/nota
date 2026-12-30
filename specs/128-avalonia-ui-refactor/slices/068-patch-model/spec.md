# Edit tool patches through a presentation model

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 068 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to edit, undo, save and run tool patches as before while the Patch editor only draws what a tested model decides.

## Acceptance scenarios

1. Every change to the patch is one undo step and is saved at once. A change that changes nothing is neither.
2. A draft can be looked at, but not edited. Allowing it starts Undo again; discarding it brings the user's patch back.
3. A patch changed elsewhere shows its new boxes. A deleted one closes its editor.
4. A run that fails marks its box and says why, until the next change.

## Functional requirements

- **FR-001**: The patch, its undo steps, the draft and the last run's error live in one model without Avalonia types.
- **FR-002**: Texts, keys, the saved format and the window's look stay the same.

## Success criteria

- **SC-001**: None of the package's entries is left in the architecture baseline.
- **SC-002**: Each scenario has a check with an observed result.
