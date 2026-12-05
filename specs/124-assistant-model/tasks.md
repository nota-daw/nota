---

description: "Tasks for the Assistant model (#607)"
---

# Tasks: Assistant model

**Input**: Design documents from `specs/124-assistant-model/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: included — the smoke test is the PR gate (constitution IV), and SC-005/SC-007 and the
undo / confirmation rules are only verifiable by automated checks. All checks go in
`tests/Nota.SmokeTest/AssistantModelTests.cs` under `--assistant-model` (in the full run) and
never touch the network: they use `FakeModelServer`.

**Organization**: by user story; one branch and one PR (spec clarification Q2), one commit (or
more) per phase. Phase 5 (tool safety) is split into one commit per tool group.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: US1–US4 from spec.md

---

## Phase 1: Setup

- [X] T001 Add English strings to `src/managed/Nota.Application/Localization/en.json`: `prefs.assistant.*` (page title, Source, Search only, Ollama, OpenAI-compatible, Bundled model, Address, examples line, On this computer, Not on this computer, Unencrypted, Key, Forget key, Connect, Refresh, Connected · {0} models, Couldn't reach {0}, The server refused the key, No models on this server, Ollama: pull a model with `ollama pull <name>`, Model name, Tools: yes/no/unknown, search placeholder), `assistant.model.*` (picker: Search only, Settings…, Connect a model…; Chats, New chat, Rename, Delete, Stop, Ask, Act, Ask/Act tooltip, Allow, Allow for this request, Deny, "The model didn't answer ({0}) — here is what the manual says.", "Earlier messages summarised for the model", "Assistant is editing — Undo stops it", "This model can't act in the project", "Switch to Act to let the assistant change the project", "Recording — answering from the manual only", "Stopped after {0} tool calls", remote-confirmation title/body/Allow/Cancel) — run `DesignTokenCheck.Localization` afterwards — *done for Phases 1–3 only: the localization check fails on keys nothing uses yet, so each later phase adds its own strings with the code that uses them*
- [X] T002 [P] Create `tests/Nota.SmokeTest/FakeModelServer.cs`: `HttpListener` on a free loopback port speaking both protocols per `contracts/model-servers.md` (`/api/tags`, `/api/show`, `/api/ps`, `/api/chat` NDJSON; `/api/v0/models` (toggleable 404), `/v1/models`, `/v1/chat/completions` SSE with tool calls split across chunks by `index`); scripted turns (`Enqueue(reply)`), records received requests and headers, can delay, return a status, close mid-stream
- [X] T003 [P] Create `tests/Nota.SmokeTest/AssistantModelTests.cs` with `Run()` returning `(bool, string)` checks, and wire `--assistant-model` (alone) plus the full run in `tests/Nota.SmokeTest/Program.cs`

---

## Phase 2: Foundational (blocks every story)

- [X] T004 Create the port in `src/managed/Nota.Application/Assistant/Model/IChatModel.cs`, `ModelInfo.cs`, `ChatDelta.cs`: `IChatModel` (ListModelsAsync, DescribeAsync, ChatAsync), `ChatRequest`, `WireMessage` (role system/user/assistant/tool, content, tool calls, tool call id/name), `ToolSchema`, `ChatDelta` (TextDelta, ToolCallDelta, EndDelta), `ModelInfo` (Id, DisplayName, SizeBytes?, Family?, Parameters?, Quantization?, ContextLength?, Tools `Yes | No | Unknown`), `ModelServerException(Kind: Unreachable | Unauthorized | NotFound | ToolsUnsupported | BadResponse | Timeout)` whose message never contains the key — exactly as `contracts/model-servers.md`
- [X] T005 Add the assistant-model settings to `src/managed/Nota.Application/Settings.cs` per data-model.md § ModelSourceSettings: `AssistantSource` (`SearchOnly | Ollama | OpenAiCompatible | Bundled`, "default `SearchOnly`"), `AssistantOllamaAddress` ("default `http://localhost:11434`"), `AssistantOpenAiAddress` (empty), `AssistantModel` (string?, per source — store as a map source→model), `AssistantBundledModelId` (string?), `AssistantConfirmedHosts` (string[]), `AssistantToolSupport` (map `"<server>|<model>" → Yes | No`); doc comments in the file's style; no key field — *`AssistantBundledModelId` left for Phase 7, where it is first used*
- [X] T006 [P] Create `src/managed/Nota.Application/Assistant/Model/RemoteHost.cs`: `IsOnThisComputer(Uri)` = host is `localhost` or every resolved address is loopback (`127.0.0.0/8`, `::1`), resolution with a 1 s timeout, unresolvable ⇒ not on this computer; `IsUnencryptedRemote(Uri)` (R10); smoke checks for localhost, 127.0.0.5, [::1], 192.168.1.10, example.com
- [X] T007 [P] Create `src/managed/Nota.Infrastructure/Ai/ModelServers/AddressNormalizer.cs` per contracts § Address handling ("a bare `host:port` gets `http://`", trailing `/` and "`/v1` suffix stripped for the OpenAI-compatible kind"); smoke checks for each rule — *lives in `src/managed/Nota.Application/Assistant/Model/ModelAddress.cs`: Preferences and ModelConnection need it, and Application cannot reference Infrastructure*

**Checkpoint**: port, settings and address handling in place (`--assistant-model` green). T008–T009 moved to the start of Phase 4: US1 doesn't need the streaming seam, US2 is its first user.

---

## Phase 3: User Story 1 — Connect my own model server and pick a model (P1) 🎯 MVP

**Goal**: Preferences ▸ Assistant connects to Ollama or an OpenAI-compatible server, lists its models, and the picked model persists and shows in the panel.

**Independent Test**: quickstart § Manual 1–2 and 9; `--assistant-model` client checks.

- [X] T010 [P] [US1] Create `src/managed/Nota.Infrastructure/Ai/ModelServers/OllamaClient.cs` implementing `IChatModel` per contracts § Ollama: list from `/api/tags` (name, size, family, parameter_size, quantization_level), describe from `/api/show` (`capabilities` contains `"tools"` ⇒ Tools Yes else No; `model_info["*.context_length"]`), `IsLoadedAsync` from `/api/ps`, chat as NDJSON stream with `options.num_ctx` and `temperature`, tool calls with object arguments re-serialised to JSON, tool results as `{"role":"tool","tool_name","content"}`; status → `ModelServerException` kinds; 5 s timeout for list/describe (R9); `HttpClient` per instance, cancellation honoured mid-stream
- [X] T011 [P] [US1] Create `src/managed/Nota.Infrastructure/Ai/ModelServers/OpenAiCompatibleClient.cs` per contracts § OpenAI-compatible: list tries `/api/v0/models` (404 ⇒ skip) then `/v1/models`; `Authorization: Bearer` only when a key is set; chat via SSE until `[DONE]`, assembling `delta.tool_calls[]` fragments by `index` into complete `ToolCallDelta`s; 401/403 ⇒ Unauthorized, 404 ⇒ NotFound, 400/422 mentioning `tool`/`function` ⇒ ToolsUnsupported
- [X] T012 [US1] Smoke checks in `tests/Nota.SmokeTest/AssistantModelTests.cs` against `FakeModelServer`: both lists parse (incl. missing optional fields), `/api/v0` fallback, tool-call fragments reassembled, every error kind, request headers carry the key only when set, cancel mid-stream ends the enumeration
- [X] T013 [US1] Create `src/managed/Nota.Application/Assistant/Model/ModelConnection.cs`: builds the active `IChatModel` from settings + key (key read from `SecretStore` account `assistant/<host>` on a background task), `ConnectAsync()` → models or error, caches the list, tool-support verdicts per R2 (Ollama/LM Studio from capabilities; otherwise Unknown until learned; stored in `AssistantToolSupport`, cleared by Refresh), raises `Changed`
- [X] T014 [US1] Key handling: write/forget the key through `Nota.Infrastructure.SecretStore` (`assistant/<host>`); when `SecretStore.IsAvailable` is false keep it for the session only and say so on the page; smoke check SC-007 — connect with key `sk-test-SECRET123` to the fake server, then assert the string is absent from the settings file, the app log and any `ModelServerException.Message` — *checked: settings JSON and every ModelServerException message; nothing in this code logs the key*
- [X] T015 [US1] Create `src/managed/Nota.App/PreferencesWindow.Assistant.cs` per contracts/ui.md § Preferences ▸ Assistant items 1–5 (source segmented without *Bundled model* until Phase 7; address + badge; key box hidden for loopback Ollama; Connect/Refresh with status line; searchable model list with size, family · parameters · quantisation, context, Tools tag; empty state with the Ollama pull hint; *Model name* text box when listing fails); register the page in `src/managed/Nota.App/PreferencesWindow.cs` after MCP; style copies `PreferencesWindow.Mcp.cs` / `PreferencesWindow.Models.cs` — *source is a combo box (the Preferences pages have no segmented control)*
- [X] T016 [US1] Remote-host confirmation (FR-006, R10): a dialog in `src/managed/Nota.App/Assistant/RemoteConfirmDialog.cs` shown before the first request to a host not in `AssistantConfirmedHosts`, listing what is sent (questions, manual sections, results of project tools) and where, plus the unencrypted warning for remote `http`; Allow adds the host; changing the address to another remote host asks again — *uses the existing `ConfirmWindow` (`PreferencesWindow.ConfirmRemoteHost`), asked on Connect — the first request Nota makes to the host*
- [X] T017 [US1] Model picker in the panel header in `src/managed/Nota.App/Assistant/AssistantView.cs` per contracts/ui.md § Panel header: dropdown of the connected server's models + *Search only* + *Settings…* (opens Preferences ▸ Assistant); shows the active model's name; no server configured ⇒ *Connect a model…* link; picking switches `AssistantModel` for the next request (US1 #7) — *lives in the panel header: `AssistantModelPicker` in `src/managed/Nota.App/MainWindow.axaml`, menu in `src/managed/Nota.App/MainWindow.Assistant.cs`; palette command `prefs.assistant` added*
- [X] T018 [US1] Headless screenshots of the Preferences page (connected, error, empty, long list filtered) and the picker in all four themes via the Avalonia harness; check against DESIGN.md — done for the page (connected, filtered, error, search-only × 4 themes; fixed a duplicate "Answers from" heading and empty sections leaving dividers). Not shot: the empty-list state and the header picker flyout (needs the main window) — redo with T054.

**Checkpoint**: US1 acceptance 1–7 pass with Ollama and LM Studio; MVP of the connection.

---

## Phase 4: User Story 2 — Written answers grounded in the manual, in saved chats (P1)

**Goal**: a connected model answers from the found sections only, streams, stops, falls back; chats persist per project with history and compaction.

**Independent Test**: quickstart § Manual 3 and 8; fallback, citation and chat-store smoke checks.

- [X] T008 Extend the responder seam in `src/managed/Nota.Application/Assistant/Conversation.cs`: `ChatItem` kinds per data-model.md (`user`, `assistant` with Markdown/CitedSections/Source/FallbackReason, `tool` with `ToolStep`, `summary` with Text/Covers); `ToolStep` record (CallId, Tool, ArgumentsJson, ResultJson? "≤ 2 000 chars stored", Error?, Safety, Confirmation `NotNeeded | Allowed | AllowedForRequest | Denied | Cancelled`, DurationMs); an `ITurnSink` (AppendText, AddToolStep, UpdateToolStep, AskConfirmation → Task<ConfirmationAnswer>, Note) and `IAssistantResponder.RunTurnAsync(ChatSession, string request, ITurnSink, CancellationToken)`; adapt `ManualResponder` in `src/managed/Nota.Application/Assistant/AssistantReply.cs` to the new shape with no behaviour change (098's `--assistant` stays green) — done: `Conversation` is the ChatSession (Id, Title, Mode, ReadOnly, Revision; Insert/Replace); `RunTurnAsync(history, request, mode, sink, ct)` with a default that wraps `ReplyAsync`, so `ManualResponder` is unchanged.
- [X] T009 Adapt `src/managed/Nota.App/Assistant/AssistantView.cs` to drive `RunTurnAsync` through an `ITurnSink` implementation that marshals to the UI thread and batches text appends per frame; 098 behaviour unchanged in Search only — done: `UiSink` posts to the UI thread, streamed text drawn at most once per dispatcher pass.
- [X] T019 [P] [US2] Create `src/managed/Nota.Application/Assistant/Model/GroundedPrompt.cs` (R7): system message with fixed instructions (answer only from the numbered sections, in the question's language, cite `[k]`, say the manual doesn't cover it when no section fits, never invent controls), sections `[1]…[n]` with "≤ 4, ≤ ~3 000 chars total"; `PostProcess(markdown, sections)` turning `[k]` into `nota-manual:` links (098 `AssistantReply.ManualLink`) and rendering every other link, image and `nota:` URL as plain text; Show me attached for cited sections with steps, all found sections when none cited — done; also a "Sources:" line with the cited sections.
- [X] T020 [P] [US2] Create `src/managed/Nota.Application/Assistant/Model/ContextBudget.cs` (R8): context = model length or 8 192 when unknown; Ollama `num_ctx` = `min(model max, 16 384)`; reserve 1 024 for the reply; estimate 1 token per 3.5 chars; tool results in history truncated to 2 000 chars; `Fit(history, fixedCost)` returns the items to send or a compaction request — done (`FitChat`, `View`, `DropOldest`).
- [X] T021 [US2] Create `src/managed/Nota.Application/Assistant/Model/ModelResponder.cs` (`IAssistantResponder`): per turn run 098's search (+ e5 when installed), build messages (system + full chat history via `ContextBudget` + request), stream `TextDelta`s to the sink, post-process with `GroundedPrompt`; limits from R9 (first output 60 s when Ollama `/api/ps` says cold, else 20 s; 30 s silence between chunks); on Unreachable/BadResponse/Timeout/NotFound/empty reply fall back to `ManualResponder`'s reply with the FR-011 note and `Source = search`; NotFound also flags "pick a model again" in settings (spec edge case); Stop keeps the text written so far — done; the describe / `/api/ps` calls before the chat count against the first-output limit, so an unreachable server falls back in time; Search only answers like 098 without a note; NotFound clears the pick.
- [X] T022 [US2] Compaction (FR-027): when `ContextBudget` asks, call the model once with "summarise this conversation so far for yourself, keep decisions and object names", add a `summary` item covering the replaced items (which stay in the file for the user), show the marker; if the summary call fails, drop the oldest items from the model's view instead — done inside `ModelResponder.FitAsync`.
- [X] T023 [P] [US2] Project key: add `uid` (GUID) to `project.json` in `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs` — "written on first save if absent, preserved by Save As, load and move"; expose it through the existing project-path access used by the assistant; smoke check: save → uid present; reload → same; save-as → same; project without uid gets one on next save — done through `IProjectStore.ProjectUid` / `ForgetProject()`; a new project saved over another bundle gets its own uid.
- [X] T024 [P] [US2] Create `src/managed/Nota.Application/Assistant/Model/ChatSession.cs` + `IChatStore.cs` and `src/managed/Nota.Infrastructure/Assistant/ChatStore.cs` per data-model.md § ChatSession: files `<DataDir>/assistant/chats/<projectKey>/<id>.json`, `index.json` `[{Id, Title, LastActivity}]` "rebuilt from the files when missing or damaged", Title "first user message, ≤ 60 chars; user-renamable", Mode "default `Act`", `FormatVersion` 1 ("unknown higher version → read-only, not overwritten"), a damaged chat "renamed `*.damaged` and skipped"; writes atomic (temp + rename) on a background task after each item; unsaved project ⇒ temporary key, re-keyed (folder renamed) on first save — done without a separate ChatSession.cs (`Conversation` is it); store in `src/managed/Nota.Infrastructure/Assistant/ChatStore.cs`.
- [X] T025 [US2] Chats UI in `src/managed/Nota.App/Assistant/AssistantView.cs` per contracts/ui.md: *Chats* button with the project's list (title, relative time, rename, delete with confirmation), *New chat* replaces *Clear*, the most recent chat opens with the project; switching project switches the list; Search only keeps 098's session-only conversation (FR-025) — done: Chats (list) and New chat (+) in the panel header, shown only with a server source; the chat list flyout is not covered by screenshots (popup).
- [X] T026 [US2] Streaming UI: caret while streaming, **Stop** replaces Send during a turn, fallback note and compaction marker rendering in `src/managed/Nota.App/Assistant/AssistantView.cs`; cancel the turn when the panel closes or the project closes (FR-019) — done: Stop replaces Send, caret while streaming; closing the panel or switching project stops the turn.
- [X] T027 [US2] Smoke checks: scripted answer with `[1]` and a foreign link ⇒ only the manual link survives, Show me only for cited sections; no sections ⇒ "doesn't cover" instruction present in the system message; server stopped / 500 / delay past limit / empty reply ⇒ search-only reply with note within limit + 1 s (SC-005); Stop mid-stream keeps partial text; history of a 3-turn chat is sent in order; budget overflow triggers one summary call and the summary replaces the oldest items in the next request; chat store round-trip, rename, delete, damaged file skipped, index rebuilt, re-key on first save — done: 46 checks in `tests/Nota.SmokeTest/AssistantChatTests.cs` (run with `--assistant-model`).

**Checkpoint**: US2 acceptance 1–5 pass; chats survive restart and project move.

---

## Phase 5: Tool safety classification (blocks US3)

**Purpose**: every tool declares Read / Change / Destroy (R5, contracts/tools.md). One commit per tool group.

- [X] T028 Create `src/managed/Nota.Mcp/ToolSafety.cs` (`Safety` enum, `ToolSafetyAttribute`) and make `src/managed/Nota.Mcp/NotaMcpServer.cs` publish `readOnlyHint`/`destructiveHint` from it (via `McpServerToolCreateOptions` or a post-registration annotation pass)
- [X] T029 Smoke check in `tests/Nota.SmokeTest/AssistantModelTests.cs`: every `[McpServerTool]` method in `Nota.Mcp` has `[ToolSafety]`; name rules `get_*|list_*|find_*|search_*` ⇒ Read and `delete_*|remove_*|clear_*|export_*|switch_version|*overwrite*` ⇒ Destroy, with an exception list carrying a reason per entry (initially failing — the tasks below make it pass)
- [X] T030 [P] Classify `src/managed/Nota.Mcp/Tools/AiTools.cs`, `AutomationTools.cs`, `ControllerTools.cs`
- [X] T031 [P] Classify `src/managed/Nota.Mcp/Tools/DeviceTools.cs`, `DrumKitTools.cs`, `EffectRackTools.cs`
- [X] T032 [P] Classify `src/managed/Nota.Mcp/Tools/ExportTools.cs` (all Destroy), `HistoryTools.cs` (`switch_version` Destroy), `InstrumentTools.cs`
- [X] T033 [P] Classify `src/managed/Nota.Mcp/Tools/MidiControlTools.cs`, `MidiFxTools.cs`, `MidiRackTools.cs`, `MidiTools.cs`
- [X] T034 [P] Classify `src/managed/Nota.Mcp/Tools/MixerTools.cs`, `MosaicTools.cs`, `PluginTools.cs`, `PresetTools.cs` (preset save over an existing one = Destroy)
- [X] T035 [P] Classify `src/managed/Nota.Mcp/Tools/ProjectTools.cs` (open/new/close discarding changes = Destroy), `RackTools.cs`, `RhythmTools.cs` — done: Nota.Mcp has no open/new/close-project tools; 120 Read, 249 Change, 27 Destroy overall.
- [X] T036 [P] Classify `src/managed/Nota.Mcp/Tools/SampleLibraryTools.cs`, `SampleTools.cs`, `SessionTools.cs`, `SettingsTools.cs`
- [X] T037 [P] Classify `src/managed/Nota.Mcp/Tools/ThemeTools.cs`, `TrackTools.cs`, `TransportTools.cs`, `TwinTools.cs`

**Checkpoint**: T029 green; the MCP server publishes hints.

---

## Phase 6: User Story 3 — Tell it what to do in the project (P2)

**Goal**: in Act mode the model calls Nota's tools in-process, with steps, confirmations, one Undo, Ask mode and the recording guard.

**Independent Test**: quickstart § Manual 4–7; scripted tool-loop smoke checks.

- [X] T038 [US3] Extract `RegisterToolServices(IServiceCollection)` from `McpService.ShareServices` in `src/managed/Nota.App/Mcp/McpAppServices.cs` (plus engine, dispatch, refresh) and use it for both the Kestrel host and a standalone `IServiceProvider` for the assistant; no behaviour change for MCP — done: `McpService.RegisterToolServices` / `BuildToolServices`; the MCP server keeps its registration path, the Assistant builds its provider from the same method.
- [X] T039 [US3] Create `src/managed/Nota.Mcp/ToolCatalog.cs` + `ToolDescriptor.cs` (R3): reflect `[McpServerToolType]` types in `Nota.Mcp`, wrap each `[McpServerTool]` method with `AIFunctionFactory.Create(method, args => ActivatorUtilities.CreateInstance(sp, type), new AIFunctionFactoryOptions { Name, Description })`; descriptor = Name, Description, Group, Schema (`AIFunction.JsonSchema`), Safety, AssistantOnly, Function — done in `src/managed/Nota.Mcp/Assistant/ToolCatalog.cs`: name, description and schema come from `McpServerTool.Create` (identical to the server by construction), the call from `AIFunctionFactory` over the same method.
- [X] T040 [US3] Parity smoke check: start `NotaMcpServer` on a free port with the shared registration, call `tools/list`, assert names, descriptions and input schemas equal `ToolCatalog.All` (excluding `AssistantOnly`) — done: `tools/list` over the loopback transport equals the catalog (396 tools).
- [X] T041 [P] [US3] Extract the BM25 core of `src/managed/Nota.Application/Assistant/ManualSearch.cs` into `src/managed/Nota.Application/Assistant/Bm25Index.cs` (generic over a document of weighted text fields) and make `ManualSearch` use it — `--assistant` and `--assistant-eval` results unchanged — done: `Bm25Index` (plus `ScoreWords`/`NamedBy` for the tool picker); `--assistant` and `--assistant-eval` unchanged (35/40 words only).
- [X] T042 [US3] Create `src/managed/Nota.Mcp/ToolSelector.cs` (R4): documents = name split on `_`, description, parameter descriptions, group name; BM25 over them fused with e5 cosine when the manual-search model is installed (tool vectors cached like section vectors in `<DataDir>/assistant/`); query = request + previous user message; returns top 12 + always-on `find_tools`, `get_session`, `get_session_selection`; Ask mode filters to Read before ranking; target "< 30 ms" — done without e5 for tools (find_tools and a small EN/RU verb map — delete → remove, удали → remove… — cover requests whose words miss); each query word first brings its best tool named by it, the rest by score; always-on: `get_overview` (the project snapshot; `get_session` is the clip grid) and `find_tools`; undo/redo never offered.
- [X] T043 [US3] Implement the assistant-only `find_tools` tool in `src/managed/Nota.Mcp/ToolSelector.cs`: input `{"query": string, "limit"?: int ≤ 10}` → `[{name, description}]`, adds results to the turn's offered set; Safety Read; not registered with the MCP server — done in `ToolExecutor` (assistant-only, not published).
- [X] T044 [P] [US3] Create `src/managed/Nota.Mcp/SchemaValidator.cs` for the subset `AIFunctionFactory` emits (`type`, `properties`, `required`, `enum`, `items`, `minimum`/`maximum`, nullable unions; unknown properties are an error), returning `<path> <problem>` messages
- [X] T045 [US3] Create `src/managed/Nota.Mcp/ToolExecutor.cs` per contracts/tools.md § Executor: refuse not-offered tools, Ask-mode Change/Destroy, any tool while recording, schema mismatches — each with the contract's English error text; Destroy ⇒ `AskConfirmation` unless the turn's `AllowAllDestructive` is set (Allow for this request sets it); run, time, serialise the result, store ≤ 2 000 chars — done: also opens the request's undo group at the first change and closes it when the turn is disposed (R6).
- [X] T046 [US3] Tool loop in `src/managed/Nota.Application/Assistant/Model/ModelResponder.cs`: send offered tool schemas in Act/Ask when the model's Tools ≠ No; on `ToolCallDelta` run the executor, append the assistant tool-call message and the tool result, continue; caps "25 tool calls per request" and "3 consecutive failed tool calls" with the chat note; model with Tools = No and a request that needs a change ⇒ manual answer + "can't act" note (US3 #5); `ToolsUnsupported` from the server ⇒ mark No (R2) and retry once without tools — done; a model that can't call tools and a request that reads like a change ⇒ the manual answer with "can't act" note; the "ignores tools three times" heuristic of R2 is not implemented (a 400 from the server is).
- [X] T047 [US3] Create `src/managed/Nota.App/Assistant/AssistantUndoScope.cs` (R6): on turn start in Act mode call `BeginUndoGroup` on the UI thread, `EndUndoGroup` in `finally`; in `src/managed/Nota.App/MainWindow.Commands.cs` make Undo / Redo cancel a running turn and wait for the scope to close before undoing; working bar "Assistant is editing — Undo stops it" while open — done without a separate class: the undo group lives in the tool turn (Nota.Mcp), `AssistantView.StopTurnAsync` + `MainWindow.StopAssistantEditsAsync` make Undo / Redo (menu, shortcut, phone) stop the request and wait first; the working bar shows once a changing step runs.
- [X] T048 [US3] Recording guard: when `IAudioEngine.IsRecording` is true at turn start, run search-only with the recording note; recording starting during a turn cancels it (FR-018); Ask/Act switch shows Ask, disabled, while recording
- [X] T049 [P] [US3] Create `src/managed/Nota.App/Assistant/ToolStepView.cs` per contracts/ui.md § Tool step (collapsed row: safety icon, name, ✓/✕ and duration; expanded: arguments and result as formatted JSON code blocks via `MarkdownView`, copyable)
- [X] T050 [P] [US3] Create `src/managed/Nota.App/Assistant/ConfirmationCard.cs`: plain-words summary from tool name + arguments (e.g. *Delete track "Bass"*, track/clip names looked up via read-only tools), buttons *Allow* · *Allow for this request* · *Deny*, Return = Allow, Esc = Deny, no timeout — done; the plain words are the tool's name and arguments with track names looked up (e.g. *Remove track (trackId 5 “Bass”)*).
- [X] T051 [US3] Ask / Act switch next to Send in `src/managed/Nota.App/Assistant/AssistantView.cs`, stored in the chat's `Mode` ("default `Act`"), tooltip from T001
- [X] T052 [US3] Smoke checks with a scripted 4-call request on a test project: steps recorded with arguments/results; one engine Undo restores the pre-request state and one Redo re-applies it (SC-004 undo part); a Destroy call asks — Deny ⇒ nothing changed and the model receives `the user denied this action`; *Allow for this request* ⇒ the next Destroy in the same request doesn't ask, the next request asks again; unoffered tool and bad arguments refused without running; Ask mode offers no Change/Destroy tool; recording ⇒ no tool runs; 26th call stops the request; Undo during a running turn cancels it first; a Russian request with no BM25 hits still reaches tools through `find_tools` — done in `tests/Nota.SmokeTest/AssistantToolTests.cs` (37 checks); "Undo during a running turn cancels it first" is app-side and checked by hand (headless).
- [X] T053 [US3] Create the demo project `tests/Nota.SmokeTest/Fixtures/assistant-demo` (tracks Kick, Bass, Pad, Drums with a few clips) and the 20-task action set `tests/Nota.SmokeTest/Fixtures/assistant-tasks.json` (request, language, expected state checks via read-only tools, whether a confirmation is expected); create `tests/Nota.SmokeTest/AssistantModelEval.cs` wiring `--assistant-model-eval <url> <model>` that runs spec 098's 40 questions (SC-003, citation-only check automatic, correctness printed for review) and the 20 tasks (SC-004) and prints pass rates; not part of the full run — done: the demo project is built in code (Kick, Bass, Pad, Drums) rather than a fixture folder; `--assistant-model-eval [--model] [--url] [--source openai] [--only n]`; not run here (no model server).
- [X] T054 [US3] Headless screenshots: tool steps collapsed/expanded, confirmation card, working bar, Ask/Act, in all four themes — done: tool steps collapsed/expanded, confirmation card, working bar, Ask/Act while recording, × 4 themes.

**Checkpoint**: US3 acceptance 1–8 pass on a mid-size tool-capable model.

---

## Phase 7: User Story 4 — A model bundled with Nota (P3)

**Goal**: no server needed: the model store installs a runtime and a default Qwen2.5 model; users can add GGUF files or URLs.

**Independent Test**: quickstart-style run on a machine with no model server; add, activate and remove a custom GGUF.

- [ ] T055 [US4] Benchmark (R11): on an Intel Mac and a budget Windows laptop run `--assistant-model-eval` with Qwen2.5-Instruct 0.5B and 1.5B through `llama-server` and through onnxruntime-genai (checked against the pinned ORT 1.23.2); record time to first token, tokens/s, SC-003 and SC-004 rates and peak memory in `specs/124-assistant-model/research.md` § R11 and confirm or replace the runtime decision
- [ ] T056 [US4] Mirror the runtime binaries (macOS arm64/x64, Windows x64/arm64, Linux x64, and a CI build for linux-aarch64 from the pinned llama.cpp tag) and the Qwen2.5-Instruct Q4_K_M GGUFs (0.5B, 1.5B) as `nota-daw/nota-models` releases; record URL, sha256 and size of each
- [ ] T057 [US4] Add to `src/managed/Nota.Infrastructure/ModelStore/ModelCatalog.cs`: the runtime per RID (pinned URL/sha256/size, like the ORT runtime) and an `AiModels.Assistant` entry with the default model chosen by memory ("1.5B on machines with at least 8 GB of memory, 0.5B otherwise"), licence Apache-2.0 and source link; strings in `en.json`
- [ ] T058 [US4] Custom models in `src/managed/Nota.Infrastructure/ModelStore/ModelStore.cs` and `src/managed/Nota.App/PreferencesWindow.Models.cs`: add a GGUF file (copied into the store) or a URL with an optional sha256 (verified when given), show size and licence ("unknown licence" when not read from GGUF metadata `general.license`), mark the active one, Remove deletes its files (FR-021)
- [ ] T059 [US4] Create `src/managed/Nota.App/Assistant/BundledRuntime.cs`: start `llama-server` on a random loopback port with the active GGUF, `--jinja`, `--threads max(1, cores/4)`, below-normal process priority; health-wait; expose an `OpenAiCompatibleClient` to `ModelConnection` as source *Bundled model*; stop after "10 min without a request" and on app exit; restart on the next question; crash ⇒ fallback reply and restart once
- [ ] T060 [US4] Add *Bundled model* to the source segment in `src/managed/Nota.App/PreferencesWindow.Assistant.cs` with a link to the model store entry; picker lists installed bundled models
- [ ] T061 [US4] Add `LICENSES/third-party.md` rows for llama.cpp (`llama-server`, MIT) and Qwen2.5-Instruct weights (Apache-2.0), with versions and URLs
- [ ] T062 [US4] Smoke checks without downloading: catalog entries well-formed (sha256 64 hex, sizes > 0, every RID covered), default-model choice by memory, custom GGUF add/remove deletes files, `BundledRuntime` command line built as specified (process start stubbed), idle timer stops the process

**Checkpoint**: US4 acceptance 1–3 pass on the two benchmark machines.

---

## Phase 8: Polish & cross-cutting

- [X] T063 [P] `CHANGELOG.md` `[Unreleased]` Added entries: model servers + picker, grounded answers, saved chats, acting through tools with confirmations and one Undo, Ask/Act, bundled model; Changed: Clear → New chat when a model is on
- [ ] T064 [P] Run the `nota-features` skill (FEATURES.md) and the `nota-docs` skill: a new manual page "Assistant with a model" (EN + RU) covering Ollama / LM Studio setup, the picker, Ask/Act, confirmations, chats, privacy of remote servers, the bundled model; screenshots from T018/T054
- [ ] T065 [P] Send the new strings to nota-translations for RU (and check `DesignTokenCheck.Localization`)
- [ ] T066 Audio check (SC-006): play the busiest bundled demo while running quickstart § Manual 3–5; engine xrun counter unchanged vs panel closed; record in the PR
- [ ] T067 Run `--assistant-model-eval` against Ollama `qwen2.5:7b-instruct`; record SC-003 / SC-004 rates in the PR
- [ ] T068 Re-check the Nota Compliance Checklist in spec.md (SPDX headers on every new file, licence rows, no audio-thread work, CHANGELOG, DESIGN.md) and tick it
- [ ] T069 `scripts/build-win.ps1` (and `scripts/build.sh` on macOS/Linux in CI) green; then `/speckit-converge` reports Converged

---

## Dependencies & Execution Order

- **Phase 1 → Phase 2** → everything else.
- **US1 (Phase 3)** needs Phase 2. **US2 (Phase 4)** needs US1 (a connected model). **Phase 5** needs only Phase 1–2 and can run in parallel with US1/US2. **US3 (Phase 6)** needs US2 (turn loop) and Phase 5. **US4 (Phase 7)** needs US1's `OpenAiCompatibleClient` and `ModelConnection`; T055–T056 (benchmark, mirroring) can start any time after T053's eval tool exists. **Phase 8** last.
- Within US3: T038 → T039 → T040; T041 → T042 → T043; T044 → T045 → T046; T047/T048 after T046.

## Parallel examples

- Phase 2: T006 and T007 together.
- US1: T010 and T011 together, then T012.
- US2: T019, T020, T023, T024 together.
- Phase 5: T030–T037 all in parallel (different files), each its own commit.
- US3: T041, T044, T049, T050 together.

## Implementation strategy

1. **MVP** = Phases 1–3: connect to Ollama / LM Studio and pick a model (the user's first priority).
2. Phase 4: grounded answers + saved chats — first real value from the model.
3. Phases 5–6: acting through tools.
4. Phase 7: bundled model after the benchmark.
5. Phase 8, then one PR closing #607.
