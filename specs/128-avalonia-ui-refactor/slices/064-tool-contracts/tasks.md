# Tasks · Keep the app independent of the MCP server

[Local acceptance](spec.md) · [Scope](plan.md) · [Shared PR checks](../../delivery.md)

- [x] T001 Move the contracts to `src/managed/Nota.Application/Tools`.
- [x] T002 Move the server's lifecycle and the shared catalogue to `src/managed/Nota.Mcp/ToolHost.cs`.
- [x] T003 Move the Assistant's tools to `src/managed/Nota.Mcp/Assistant/AssistantTools.cs`.
- [x] T004 Wire them in `src/managed/Nota.App/App.axaml.cs`. Use `IToolServer` and `IAssistantTools` in the windows.
- [x] T005 Cover the lifecycle and the catalogue in `tests/Nota.SmokeTest/ToolHostTests.cs`.
- [x] T006 Remove the entries from `tests/Nota.ArchitectureTests/Baseline.json` and update the inventory.
- [x] T007 Run the checks and record them in `evidence/tool-contracts.md`.
