# Contract: MCP tools

No tool is added or renamed. New arguments are optional, so existing calls keep working.

| Tool | Change |
|---|---|
| `add_automation_lane` | Accepts target `send` with `returnTrackId`. Returns the lane id, also of a lane already there |
| `get_automation_points`, `set_automation_points`, `remove_automation_lane` | Accept target `send` with `returnTrackId`; `laneId` works as before |
| `list_automation` | Unchanged; already gives `returnTrackId` |
| `reenable_automation` | Unchanged |
| `set_send` | One undo step when the level changes, none otherwise. "Not an undo step." leaves the description |

Values are 0–1.

Refused with a reason, before anything changes:

| Case | The message says |
|---|---|
| `send` without `returnTrackId` | It also needs `returnTrackId` |
| `returnTrackId` names no track, or a track that is not a return | That track is not a return |
| The track is the master | It has no sends |
| The lane would close an audio loop | The send would feed back into itself |
| Reading, writing or removing a lane that does not exist | The track has no such lane |
| `returnTrackId` and `laneId` name different lanes | They disagree; give one of them |

The engine reports only -1, so the tool checks the first three itself and treats a remaining -1 as the loop.

`tools/list` stays within its budget, checked by `McpToolsetTests`.
