# Keep the app independent of the MCP server

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 064 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want the MCP server, the Assistant and scripts to work as before while the app no longer names the server's types.

## Acceptance scenarios

1. The server follows Preferences: off, on, a port that is taken, off again. After the window closes it stays stopped.
2. The Assistant and scripts share one tool catalogue, and user tools added later reach it.
3. An outside edit still refreshes each shown view once.

## Functional requirements

- **FR-001**: The contracts the app implements for the tools live in Nota.Application. Only the composition root names Nota.Mcp.
- **FR-002**: Tools, their names, schemas and messages, settings and the startup order stay the same.

## Success criteria

- **SC-001**: No `Nota.Mcp` dependency is left in the architecture baseline (72 before).
- **SC-002**: Each scenario has a check with an observed result.
