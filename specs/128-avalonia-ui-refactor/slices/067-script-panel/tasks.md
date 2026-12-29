# Tasks · Show scripts through a presentation model

[Local acceptance](spec.md) · [Scope](plan.md) · [Shared PR checks](../../delivery.md)

- [x] T001 Move the script data to `src/managed/Nota.Application/Scripts` and add the ports in `IScriptLibrary.cs`.
- [x] T002 Implement the ports in `ScriptingService.Port.cs` and `Devices/CustomDeviceService.Trust.cs`.
- [x] T003 Add `ScriptsModel` in `src/managed/Nota.Presentation/Scripts` and cover it in `tests/Nota.UnitTests/Scripts/ScriptsModelTests.cs`.
- [x] T004 Draw the model in `ScriptsPanel.cs`, with `ScriptPicker.cs`, `ScriptConsole.cs` and `ScriptBar.cs`.
- [x] T005 Use the port in `ToolInspector.cs`, `PatchEditor.cs`, `TrustReviewWindow.cs` and the window's tool runs. Split the rows of `UserToolForm.cs`.
- [x] T006 Cover the panel on a real window in `tests/Nota.ModularUiTest/ScriptsPanelChecks.cs` and run it in the three build scripts.
- [x] T007 Remove the entries from `tests/Nota.ArchitectureTests/Baseline.json` and update the inventory and the text list.
- [x] T008 Run the checks and record them in `evidence/script-panel.md`.
