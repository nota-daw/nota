# Plan · Preserve external refresh boundaries

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Confine concrete wiring to the integration adapter. Own reconnect and shutdown subscriptions per connection. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Mcp/McpAppServices.cs`
- `src/managed/Nota.App/MainWindow.Remote.cs`
- `src/managed/Nota.App/Mcp/ThemeAccess.cs`
- `src/managed/Nota.App/Remote/ConnectPhoneView.cs`
- `src/managed/Nota.App/Remote/QrView.cs`
- `src/managed/Nota.App/Remote/RemoteService.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/integrations.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
