# Give phone connection screens a port

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 066 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to connect and forget phones as before while the app no longer names the phone server's types.

## Acceptance scenarios

1. Remote follows Preferences: off, on, a port that is taken, off again. After the window closes it stays stopped.
2. The popup shows the address, the QR and the code with its countdown, then the connected phones.
3. Preferences lists the trusted phones. A forgotten phone has to pair again.

## Functional requirements

- **FR-001**: Connection state reaches the window, the popup and Preferences through one port in Nota.Application, implemented in Nota.Remote.
- **FR-002**: Only the composition root names Nota.Remote.
- **FR-003**: Pairing, the file of trusted phones, the address choice and the messages stay the same.

## Success criteria

- **SC-001**: No `Nota.Remote` dependency is left in the architecture baseline.
- **SC-002**: Each scenario has a check with an observed result.
