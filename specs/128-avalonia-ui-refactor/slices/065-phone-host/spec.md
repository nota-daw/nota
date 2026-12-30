# Take the phone host contract out of MainWindow

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 065 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want my phone to control Nota as before while the window no longer implements the phone's contract.

## Acceptance scenarios

1. A phone selects a track, turns the loop on and undoes an edit. Nota shows each change once.
2. The Session's selection, the controller's focus and the theme reach the phone as before.
3. A phone control binds and drives a MIDI Learn mapping. Its id and name stay the same.
4. After the window closes, no service holds it.

## Functional requirements

- **FR-001**: The contract and its data live in Nota.Application. MainWindow doesn't implement it.
- **FR-002**: The phone's messages, colours, mapping ids and names stay the same.
- **FR-003**: Whether a script is running comes to the window as an input, not from `App.Services`.

## Success criteria

- **SC-001**: No Nota.Remote contract type is left in the architecture baseline. The connection types stay for package 066.
- **SC-002**: Each scenario has a check with an observed result.
