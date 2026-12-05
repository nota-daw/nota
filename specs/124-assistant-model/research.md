# Research: Assistant model

Decisions for [plan.md](plan.md). Each: **Decision**, **Rationale**, **Alternatives**.

## R1 — Talking to model servers: two small clients, no SDK

**Decision**: Two hand-written clients over `HttpClient` + `System.Text.Json` behind one port,
`IChatModel`:

- **Ollama** (native API): `GET /api/tags` (list: `name`, `size`, `details.family`,
  `details.parameter_size`, `details.quantization_level`), `POST /api/show` (per model:
  `capabilities` — contains `"tools"` when the model can call tools — and
  `model_info["<arch>.context_length"]`), `POST /api/chat` (NDJSON stream; `tools`,
  `message.tool_calls[].function.{name, arguments}` with arguments as a JSON object;
  `options.num_ctx`, `keep_alive`).
- **OpenAI-compatible**: `GET /v1/models` (`data[].id`), `POST /v1/chat/completions`
  (SSE stream, `stream: true`; `tools` with `type: "function"`; tool calls arrive as
  `delta.tool_calls[]` fragments keyed by `index`, `function.arguments` as string pieces to
  concatenate), `Authorization: Bearer <key>` when a key is set. LM Studio's richer
  `GET /api/v0/models` (`max_context_length`, `capabilities: ["tool_use"]`) is tried first
  and silently skipped when absent.

The address is a base URL; the client appends paths and accepts a base that already ends in
`/v1` (common copy-paste from LM Studio / llama-server docs).

**Rationale**: the protocol subset is small (list, show, chat, stream), stable, and both
formats are trivially testable with a fake server. No new dependency, no licence row, full
control over cancellation, timeouts and the confirmation pause in the middle of a tool loop.

**Alternatives**: `OllamaSharp` (MIT) and the official `OpenAI` .NET SDK (MIT) — two new
dependencies for ~400 lines of code we'd still wrap; `Microsoft.Extensions.AI` `IChatClient`
with its `FunctionInvokingChatClient` — the abstractions assembly is already present
transitively (ModelContextProtocol), but the automatic function-invocation loop doesn't fit
Allow/Deny pauses, per-request undo and the call cap; we use only `AIFunction` from it (R3).
Ollama's own OpenAI-compatible `/v1` endpoint would let one client serve both, but it hides
`capabilities`, sizes and context length, which the picker and FR-004 need.

## R2 — Tool-call capability (FR-004)

**Decision**: Ollama: `capabilities` from `/api/show`. LM Studio: `capabilities` from
`/api/v0/models`. Otherwise **unknown**: the first Act request sends tools; an HTTP 400/422
whose body mentions tools/functions, or a reply that ignores tools three requests running
while the user asked for an action, marks the model *no tools*. The verdict is remembered per
`(server, model)` in settings and reset by Refresh.

**Rationale**: no portable capability flag exists for OpenAI-compatible servers.

## R3 — Calling the MCP tools in-process (FR-012)

**Decision**: A `ToolCatalog` in `Nota.Mcp` reflects the same `[McpServerToolType]` classes the
MCP server registers and wraps each `[McpServerTool]` method with
`AIFunctionFactory.Create(method, createInstance, options{ Name, Description })`
(Microsoft.Extensions.AI.Abstractions, already shipped with ModelContextProtocol 2.1). The
instance comes from `ActivatorUtilities.CreateInstance` over an `IServiceProvider` built from
the **same** service registrations the MCP server uses — `McpAppServices` gets one
`RegisterToolServices(IServiceCollection)` that both the Kestrel host and the catalog call.
The JSON schema sent to the model is `AIFunction.JsonSchema`; results are serialised with the
same options. A smoke test asserts the catalog's names, descriptions and schemas equal what the
MCP server lists (`tools/list` over the loopback transport).

**Rationale**: the issue requires "the same tool implementations as `Nota.Mcp`, in-process,
with no network server". Sharing the registration keeps them identical by construction.

**Alternatives**: calling the loopback MCP server over HTTP — requires the server to be on and
a port; `McpServerTool.InvokeAsync` — needs a fake `RequestContext`/`McpServer`, brittle across
SDK versions.

## R4 — Picking 10–15 tools per turn (FR-013)

**Decision**: `ToolSelector` scores tool *documents* (name split on `_`, description, parameter
descriptions, tool-group name) with the BM25 core extracted from `ManualSearch` into a reusable
`Bm25Index` (no behaviour change for the manual), fused with e5 cosine when the manual-search
model is installed (tool vectors cached like section vectors). The query is the user's message
plus the previous user message (follow-ups). The top 12 are offered, plus three always-on tools:
`find_tools` (a meta tool: "search Nota's tools by English keywords" → names + descriptions; tools
it returns join the offered set for the rest of the request), `get_session` (the existing
read-only project summary) and `get_session_selection`. `find_tools` is assistant-only (not
published over MCP). Ask mode filters to
read-only tools before ranking.

**Rationale**: tool descriptions are English; a Russian request matches nothing in BM25. e5 is
multilingual but optional, so `find_tools` lets the model — which does understand Russian —
search in English itself. It also recovers from a poor first pick without a second model call
up front.

**Alternatives**: an extra model call to translate/rewrite the request every turn — doubles
latency on small models; offering all 424 tools — exceeds context and accuracy of local models.

## R5 — Tool safety classes (FR-016, FR-016a)

**Decision**: A new attribute in `Nota.Mcp`, `[ToolSafety(Safety.Read | Safety.Change |
Safety.Destroy)]`, is required on every `[McpServerTool]` method. It also sets the MCP
annotations the server publishes (`readOnlyHint`, `destructiveHint`) so external clients
benefit. `Destroy` = removes project content (tracks, clips, devices, notes, automation,
sends, versions' state via `switch_version`), overwrites or deletes files, exports, discards
unsaved changes. A smoke test fails when any tool lacks the attribute, and cross-checks names
(`delete_*`, `remove_*`, `clear_*`, `export_*`, `switch_version`, `*_overwrite*` must be
`Destroy`; `get_*`, `list_*`, `find_*` must be `Read`). Classifying the 424 existing tools is a
task of its own (one commit per tool group).

**Rationale**: keeps the list with the tools (spec), enforced by test.

**Alternatives**: a central name list — drifts; using only the SDK's `Destructive`/`ReadOnly`
properties — their defaults make "not set" indistinguishable from "set", so the test can't
enforce a decision.

## R6 — One Undo step per request (FR-015)

**Decision**: The request opens an engine undo group on the UI thread when it starts in Act
mode (`BeginUndoGroup`) and closes it when it ends, however it ends (finally). Tool `Mutate`
calls nest inside (the engine counts depth, `EngineRuntime::beginUndoGroup`), so the whole
request collapses into one entry. While a request runs, the app's Undo / Redo commands first
cancel the request (closing the group), then act — so Undo never lands inside an open group.
The group is labelled with the request text (truncated) where the history UI shows labels.

**Consequence for the spec**: an edit the user makes by hand *while* a request is running
joins that request's Undo step (the engine's undo is a snapshot stack and cannot pull one
interleaved edit out). The spec's edge case is updated to say so; the panel shows a
"working…" state so this is visible.

**Alternatives**: a new C ABI to collapse a range of undo entries after the fact — still can't
separate interleaved hand edits, and adds engine surface (AR-7, smoke test) for no gain.

## R7 — Grounded answers (FR-008, FR-009)

**Decision**: Each turn the manual search runs first; the top sections (≤ 4, ≤ ~3 000 chars
total) go into the turn's system message, numbered `[1]…[n]`, with the instruction to answer only
from them, in the question's language, citing `[k]`. Nota post-processes the streamed Markdown:
`[k]` → link to section k (`nota-manual:` scheme from spec 098); every other link, image and
`nota:` URL the model wrote is rendered as plain text. Show me is attached by Nota for the cited
sections that have steps (all found sections if the model cited none). No sections found →
the instruction says to reply that the manual doesn't cover it.

## R8 — Chat sessions, context and compaction (FR-025–FR-027)

**Decision**: Storage `<DataDir>/assistant/chats/<projectKey>/<chatId>.json` (+ `index.json`
with titles and times). `projectKey` is a new `uid` (GUID) field in the project's
`project.json`, written on first save and kept on Save As / move (so moving or renaming keeps
the chats); an unsaved project uses a temporary key that is re-keyed on first save. Copying a
project folder copies the `uid`, so both copies see the same chats — accepted and documented.
A chat file stores messages (user, assistant, tool step, summary) and the Ask/Act mode.

Context budget = model context length (R2; default 8 192 when unknown; Ollama `num_ctx` set to
`min(model max, 16 384)`) minus the reply reserve (1 024) minus the turn's sections and tool
schemas. Tokens are estimated at 1 per 3.5 characters. When the history exceeds the budget, the
oldest turns are replaced by one summary written by the same model ("summarise this
conversation so far for yourself, keep decisions and object names") and a marker appears in the
chat; if the summary call fails, the oldest turns are dropped instead. Tool results stored in
history are truncated to 2 000 characters.

**Alternatives**: chats inside the project bundle (`.assistant/` like `.history/`) — would travel
with a shared project, which the clarification ruled out; keyed by path — breaks on move.

## R9 — Limits (FR-007, FR-011, FR-017)

| Limit | Value |
|---|---|
| Connect / list models | 5 s |
| First output of a round | 2 min when the server reports the model loaded (Ollama `/api/ps`); 10 min when it is loading or can't say (OpenAI-compatible servers load on demand). The panel shows Loading / thinking with the seconds waited; Stop ends the wait. Server details (model info, loaded): 30 s |
| Silence between streamed chunks | 30 s |
| Tool calls per request | 25 |
| Consecutive failed tool calls | 3 |
| Destructive-call confirmation | no timeout (the request waits; Stop cancels) |

## R10 — Remote addresses (FR-006)

**Decision**: "On this computer" = the host resolves only to loopback (`localhost`, `127.0.0.0/8`,
`::1`). Anything else shows a "Not on this computer" badge and, before the first request to that
host, a one-time confirmation stored per host in settings. Plain `http://` to a non-loopback host
additionally warns that the key and data travel unencrypted.

## R11 — Bundled runtime (US4, FR-020–FR-022)

**Decision (provisional, confirmed by the benchmark task)**: ship **llama.cpp's `llama-server`**
as a store-downloaded runtime (MIT, pinned per platform by URL + sha256 on
`nota-daw/nota-models` releases, like ONNX Runtime), started by Nota on a random loopback port
with the chosen GGUF, `--threads` = max(1, cores/4), below-normal process priority, `--jinja`
for tool-call templates. Nota then talks to it with the OpenAI-compatible client (R1), so the
whole answer/tool path is shared. Idle unload = stop the process after 10 min without a request
(and immediately on low memory warnings where the OS gives them). The default Qwen2.5-Instruct
GGUFs (Q4_K_M; 0.5B ≈ 400 MB, 1.5B ≈ 1 GB) are mirrored on `nota-models`.

The benchmark (Intel Mac, budget Windows laptop) runs the SC-003 question set and SC-004 task
set against `llama-server` and `onnxruntime-genai`; if onnxruntime-genai wins clearly, that slice
swaps the runtime behind the same `IChatModel` port.

**Rationale**: a subprocess isolates crashes and memory from the app and the audio engine,
reuses R1, needs no P/Invoke surface, and GGUF is what users already have.
**Open**: `linux-aarch64` has no official llama.cpp release build — CI builds it from the pinned
tag (task in that slice).
