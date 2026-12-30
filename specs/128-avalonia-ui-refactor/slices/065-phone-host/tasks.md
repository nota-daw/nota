# Tasks · Take the phone host contract out of MainWindow

[Local acceptance](spec.md) · [Scope](plan.md) · [Shared PR checks](../../delivery.md)

- [x] T001 Move the contracts to `src/managed/Nota.Application/Remote/RemoteContracts.cs`.
- [x] T002 Move the implementation to `src/managed/Nota.App/Remote/PhoneHost.cs` and `PhoneLook.cs`.
- [x] T003 Pass the script status through `src/managed/Nota.Application/Tools/IScriptRuns.cs`.
- [x] T004 Check the host on a real window in `tests/Nota.ModularUiTest/ExternalRefreshChecks.cs`.
- [x] T005 Remove the entries from `tests/Nota.ArchitectureTests/Baseline.json` and update the inventory.
- [x] T006 Run the checks and record them in `evidence/phone-host.md`.
