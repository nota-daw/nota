# Plan · Keep the app independent of the MCP server

**Prerequisite**: package 063. The first package of the debt plan (064–130).

## Approach

| Part | From | To |
|---|---|---|
| Dispatch, refresh, MIDI Learn, controllers, project versions, key, themes, custom devices, user tools and drafts | Nota.Mcp | `Nota.Application/Tools`, namespace `Nota.Application.Tools` |
| Starting and stopping the server, the shared catalogue | McpService in App | `ToolHost` in Nota.Mcp, seen by the app as `IToolServer` |
| The Assistant's tools | AssistantTools in App | `AssistantTools` in Nota.Mcp, seen by the app as `IAssistantTools` |
| What the tool classes are built from | McpService | `McpToolServices` in App |

App wires them in OnFrameworkInitializationCompleted, the one approved member. McpToolServices gets the script drafts and custom devices as contracts, so its scripting and App.Services dependencies go too.

The contracts move unchanged. No tool class changes, except for the namespace it reads.

## Checks

ToolHostTests (new), the MCP, Assistant, scripting and custom device parts of the smoke test, ExternalRefreshChecks on a real window, unit tests and the architecture check. No native, audio-thread or ABI edits.
