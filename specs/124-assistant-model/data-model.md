# Data model: Assistant model

Entities from [spec.md](spec.md) § Key Entities, with fields, rules and states. Types are C#
records in `Nota.Application/Assistant/Model/` unless noted.

## ModelSourceSettings *(persisted in `Settings`)*

| Field | Type | Rule |
|---|---|---|
| `Kind` | `SearchOnly \| Ollama \| OpenAiCompatible \| Bundled` | default `SearchOnly` |
| `OllamaAddress` | string | default `http://localhost:11434` |
| `OpenAiAddress` | string | empty until set; trailing `/` and `/v1` normalised (R1) |
| `Model` | string? | model id as the server names it; null = none picked |
| `BundledModelId` | string? | US4 |
| `KeyAccount` | string? | SecretStore account `assistant/<host>`; the key itself is never in settings (FR-005) |
| `ConfirmedRemoteHosts` | string[] | hosts the user allowed (R10) |
| `ToolSupport` | map `"<server>|<model>" → Yes \| No` | R2 cache, cleared by Refresh |

Kept separately per kind, so switching Ollama ↔ OpenAI-compatible doesn't lose an address.

## ModelInfo

`Id`, `DisplayName`, `SizeBytes?`, `Family?`, `Parameters?` ("7B"), `Quantization?`,
`ContextLength?`, `Tools` (`Yes | No | Unknown`). Built from the list call plus, for Ollama, a
lazy `/api/show` when the model is focused or picked.

## ChatSession *(file `<DataDir>/assistant/chats/<projectKey>/<id>.json`)*

| Field | Rule |
|---|---|
| `Id` | GUID |
| `Title` | first user message, ≤ 60 chars; user-renamable |
| `Created`, `LastActivity` | UTC |
| `Mode` | `Ask \| Act`, default `Act` (FR-016a) |
| `Items` | ordered `ChatItem`s |
| `FormatVersion` | 1; unknown higher version → read-only, not overwritten |

`index.json` next to the chats: `[{Id, Title, LastActivity}]`, rebuilt from the files when
missing or damaged. A damaged chat file is renamed `*.damaged` and skipped.

### ChatItem (discriminated by `Type`)

- `user` — `Text`.
- `assistant` — `Markdown` (post-processed, R7), `CitedSections` (section keys), `Source`
  (`model:<id>` or `search`), `FallbackReason?` (FR-011 note).
- `tool` — `ToolStep` (below).
- `summary` — `Text` written by compaction (FR-027), `Covers` = count of items replaced.
  Replaced items stay in the file for the user to scroll; only the model's view uses the summary.

### ToolStep

`CallId`, `Tool`, `ArgumentsJson`, `ResultJson?` (≤ 2 000 chars stored), `Error?`,
`Safety` (`Read | Change | Destroy`), `Confirmation` (`NotNeeded | Allowed | AllowedForRequest |
Denied | Cancelled`), `DurationMs`.

## AssistantTurn *(in memory, one per request)*

`Request` (user text), `Sections` (search hits used), `OfferedTools` (set, grows via
`find_tools`), `Mode`, `UndoGroupOpen` (bool), `AllowAllDestructive` (bool, FR-016 "for this
request"), `ToolCalls` (count), `ConsecutiveFailures`, `Cancellation`.

State: `Searching → Waiting(first output) → Streaming ⇄ CallingTool ⇄ AwaitingConfirmation →
Done | Stopped | FellBack | Failed`. Any state → `Stopped` on Stop, panel/project close,
recording start or Undo/Redo (R6). Leaving any state closes the undo group if open.

## ToolDescriptor *(in `Nota.Mcp`)*

`Name`, `Description`, `Group` (tool class), `Schema` (JSON), `Safety`, `AssistantOnly`
(`find_tools`), `Function` (`AIFunction`).

## Project key

`project.json` gains `"uid": "<guid>"` (written on first save if absent, preserved by Save As,
load and move). Older Nota ignores the unknown field; a project without one gets it on next save.
