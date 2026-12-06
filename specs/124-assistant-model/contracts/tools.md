# Contract: tools for the assistant

Research R3–R6.

## Safety attribute (required on every MCP tool)

```csharp
public enum Safety { Read, Change, Destroy }

[AttributeUsage(AttributeTargets.Method)]
public sealed class ToolSafetyAttribute(Safety safety) : Attribute { public Safety Safety { get; } = safety; }

// usage
[McpServerTool(Name = "delete_track"), ToolSafety(Safety.Destroy), Description("…")]
```

- **Read** — changes nothing: project, selection, transport, settings, files.
- **Change** — changes the project or app state and is undone by Undo (add, set, move,
  rename, mute, play/stop…).
- **Destroy** — removes project content, overwrites or deletes files, exports, switches
  versions or discards unsaved changes. Asks first in the chat (FR-016).

The MCP server publishes `readOnlyHint = (Read)`, `destructiveHint = (Destroy)`.

Checks (smoke `--assistant-model`): every `[McpServerTool]` has `[ToolSafety]`; name rules —
`get_*|list_*|find_*|search_*` ⇒ Read; `delete_*|remove_*|clear_*|export_*|switch_version|*overwrite*`
⇒ Destroy; an exception list in the test, with a reason per entry, is the only way around a rule.

## Catalog

```csharp
public sealed class ToolCatalog                       // Nota.Mcp
{
    public static ToolCatalog Build(IServiceProvider services);   // reflects [McpServerToolType]
    public IReadOnlyList<ToolDescriptor> All { get; }
    public ToolDescriptor? Find(string name);
}
```

Parity check: names, descriptions and input schemas equal the MCP server's `tools/list`.

## Executor

```csharp
public sealed class ToolExecutor
{
    // Validates args against the schema, refuses tools not in `offered`, asks for confirmation
    // on Destroy (unless the turn allowed all), runs, and returns a ToolStep.
    Task<ToolStep> RunAsync(AssistantTurn turn, string callId, string tool, string argsJson,
                            Func<ToolStep, Task<ConfirmationAnswer>> confirm, CancellationToken ct);
}
```

Refusals returned to the model as `{"error": "..."}` with these texts (English, for the model):
`tool not offered`, `arguments do not match the schema: <path> <problem>`,
`the user denied this action`, `ask mode: this tool changes the project`,
`recording is in progress`.

Schema validation covers the subset `AIFunctionFactory` emits: `type`, `properties`,
`required`, `enum`, `items`, `minimum`/`maximum`, `nullable` unions. Unknown properties are
an error.

## Undo

`AssistantUndoScope` (App): opened at turn start in Act mode on the UI thread via
`IAudioEngine.BeginUndoGroup()`, closed in `finally` via `EndUndoGroup()`. App Undo/Redo
while open → cancel the turn, await close, then undo (R6).

## `find_tools` (assistant-only)

Input `{"query": string (English keywords), "limit"?: int ≤ 10}` → `[{name, description}]`;
returned tools join `turn.OfferedTools`. Safety: Read. Not registered with the MCP server.
