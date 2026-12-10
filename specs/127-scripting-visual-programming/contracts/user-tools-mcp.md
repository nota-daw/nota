# Contract: user tools in MCP and the Assistant

## Listing

An allowed, enabled user tool appears in `tools/list` beside the built-ins:

```json
{
  "name": "user_humanize",
  "description": "Nudge timing and velocity of the selected notes. (User tool)",
  "inputSchema": {
    "type": "object",
    "properties": {
      "amount": { "type": "number", "minimum": 0, "maximum": 100, "default": 20, "description": "Percent" },
      "timing": { "type": "number", "minimum": 0, "maximum": 50, "default": 10, "description": "Milliseconds" },
      "keepDownbeats": { "type": "boolean", "default": true }
    }
  },
  "annotations": { "readOnlyHint": false, "destructiveHint": false }
}
```

- Adding, editing (allowed version), disabling or removing a tool sends
  `notifications/tools/list_changed` ([research R7](../research.md#r7)).
- `track` / `clip` / `device` parameters are integers (track index, clip index, device index),
  as in the built-ins.
- **Call result**: the `run` return value as JSON text content; `null` → `"ok"`. A failed run
  returns `isError: true` with the console error. The run is reverted.
- **The Assistant** uses the same entries (group "User") and asks before `destroy` tools, as
  for built-ins.

## Authoring operations (`ScriptTools`, FR-011a, FR-021a)

| Name | Safety | Does |
|---|---|---|
| `list_user_tools` | Read | Id, name, slug, kind, can, enabled, trust state, has draft. |
| `read_user_tool` | Read | The allowed source and declaration, and the draft if any. |
| `draft_user_tool` | Change | `{ id?, source }` — creates or replaces the draft. Fails on a syntax error or an invalid declaration, with line and column. |
| `draft_tool_patch` | Change | `{ id?, patch }` — the same for a tool patch. |
| `list_dsp_library` | Read | The DSP script summary and the intrinsic catalogue for a kind: name, inputs, outputs, description (step 4). |
| `read_custom_device` | Read | `{ track, device }` or `{ id }` → kind, source kind (`script` \| `patch`), the script or patch JSON, params, card, allowed or draft. |
| `check_dsp` | Read | `{ kind, script }` or `{ kind, patch }` → `{ ok, errors: [{ line?, col?, block?, wire?, message }] }`. Nothing is saved. |
| `draft_custom_device` | Change | `{ track?, device?, id?, kind, script? , patch? }` — a new device (added bypassed as a draft) or a draft for an existing one. |
| `list_patch_blocks` | Read | Step 7: the block catalogue for a device kind (ports, types, params). |

None of them can allow a draft, delete an item, or read or change trust. A draft is not
callable, does not listen and does not process audio until the user presses **Allow**
in the Scripts panel or the Patch editor.
