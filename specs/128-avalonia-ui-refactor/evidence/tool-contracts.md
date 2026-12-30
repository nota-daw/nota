# MCP contracts and the tool host · 064

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/064-tool-contracts/spec.md) · [Plan](../slices/064-tool-contracts/plan.md) · [Tasks](../slices/064-tool-contracts/tasks.md)

The app implements the contracts from Nota.Application. Only the composition root names Nota.Mcp.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| When the server runs, and that it stays stopped after the shutdown | ToolHost (from McpService) | ToolHostTests, ExternalRefreshChecks |
| One catalogue for the Assistant and scripts, with the user tools | ToolHost (from McpService) | ToolHostTests, ScriptingTests |
| The Assistant's tools for a request | AssistantTools (from App to Nota.Mcp) | AssistantToolTests |
| What the tool classes are built from | McpToolServices (from McpService) | ExternalRefreshChecks |

## Results

Run on Windows on 2026-12-29.

| Check | Result |
|---|---|
| `--assistant-model`, with 7 new ToolHostTests | passed |
| `--device-interface`, with the MCP toolsets and failure messages | 80 passed |
| `--scripting` | 614 passed |
| `--custom-devices` | 741 passed |
| `--external-refresh` on a real window | 40 passed |
| Unit tests | 835 passed |
| Architecture baseline | 1,468 → 1,392 entries: 72 Nota.Mcp, 3 Nota.Scripting and 1 App.Services removed, none added |

The first `--scripting` and `--custom-devices` runs each failed one timing check while other builds loaded the machine. Both passed on a second run. The full smoke test was not run locally. The native build came from another checkout: develop at the time, plus the undo fix of nota-daw/nota#1554.
