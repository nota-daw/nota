# Tasks · Give phone connection screens a port

[Local acceptance](spec.md) · [Scope](plan.md) · [Shared PR checks](../../delivery.md)

- [x] T001 Add the port and its data in `src/managed/Nota.Application/Remote/IPhoneRemote.cs`.
- [x] T002 Move the service to `src/managed/Nota.Remote/RemoteService.cs` and implement the port.
- [x] T003 Use the port in the window, `ConnectPhoneView.cs` and `PreferencesWindow.Remote.cs`. Wire it in `App.axaml.cs`.
- [x] T004 Cover the service in `tests/Nota.SmokeTest/RemoteServiceTests.cs`.
- [x] T005 Remove the entries from `tests/Nota.ArchitectureTests/Baseline.json` and update the inventory.
- [x] T006 Run the checks and record them in `evidence/phone-connection.md`.
