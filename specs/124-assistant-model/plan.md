# Implementation Plan: Assistant model

**Branch**: `feat/assistant-model` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/124-assistant-model/spec.md` (issue
[#607](https://github.com/nota-daw/nota/issues/607), approved)

## Summary

The Assistant panel (spec 098) gets a language model behind its existing
`IAssistantResponder` seam. First-class sources are a user's own **Ollama** or
**OpenAI-compatible** server, reached by two small hand-written HTTP clients that list the
server's models for a picker. Answers are grounded: the manual search runs first and only its
sections reach the model, whose citations become the only links and Show me. In **Act** mode the
model calls the same tool implementations as `Nota.Mcp`, in-process through a reflected
`ToolCatalog`; 12 tools are pre-picked per turn by BM25 (+ e5) over tool descriptions, plus a
`find_tools` meta tool. Every tool gets a required safety class (Read / Change / Destroy); Destroy
asks in the chat; a request is one engine undo group. Chats persist per project under the data
directory, keyed by a new project `uid`, and are compacted when they outgrow the model's context.
Any failure falls back to spec 098's search-only reply. The last slice adds a bundled model:
`llama-server` downloaded by the model store, run as a low-priority subprocess and reached with
the same OpenAI-compatible client, with a default Qwen2.5 GGUF.

## Nota: Read Before Planning

- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill: the Preferences page
  copies the MCP / Models pages; tool steps and the confirmation card use the panel's existing
  message chrome; the picker copies the toolbar dropdowns.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md): no new package for slices 1–4;
  slice 5's `llama-server` binary and Qwen2.5 weights get `LICENSES/third-party.md` rows and model
  store licence lines.
- **Docs** → `nota-features`, `nota-docs` (new manual page "Assistant with a model", EN + RU),
  CHANGELOG.

## Technical Context

**Language/Version**: C# / .NET 10 (managed app only); no C++ change.

**Primary Dependencies**: existing only — `System.Net.Http`, `System.Text.Json`,
ModelContextProtocol 2.1 (already referenced) and its `Microsoft.Extensions.AI.Abstractions`
(`AIFunctionFactory`, R3), Avalonia 12. Slice 5: `llama-server` (llama.cpp, MIT) as a downloaded
runtime, not a build dependency.

**Storage**: `Settings` (source, addresses, model, confirmed hosts, tool-support cache);
`SecretStore` for keys (`assistant/<host>`); `<DataDir>/assistant/chats/<projectKey>/`;
`project.json` gains `uid`.

**Audio-Thread Impact**: None. No engine change, no new command-queue traffic. HTTP, streaming,
tool selection and chat I/O run on background tasks; tool bodies already marshal to the UI thread
through `IEngineDispatch` exactly as over MCP; the undo group uses the existing
`BeginUndoGroup`/`EndUndoGroup`. Slice 5's runtime is a separate below-normal-priority process
with capped threads.

**Testing**: `tests/Nota.SmokeTest` — new `--assistant-model` (in the full run; fake server, no
network) and `--assistant-model-eval <url> <model>` (manual, SC-003/SC-004). Headless Avalonia
harness for screenshots of the Preferences page, picker, tool step, confirmation card.

**Target Platform**: macOS (arm64, x64), Windows (x64, arm64), Linux (x64, aarch64).

**Project Type**: desktop app.

**Performance Goals**: model list < 3 s (SC-002); first streamed text as soon as the server
sends it (UI append batched per frame); tool selection < 30 ms; no audio impact (SC-006).

**Constraints**: works with no internet when the server is local; key never in files/logs; Act
never runs while recording; panel never left without a reply (fallback, R9 limits).

**Scale/Scope**: 424 tools to classify; ~2 server protocols; chats per project unbounded
(index-listed, files lazy-loaded).

## Constitution Check

| Principle | Status |
|---|---|
| 0. Approved issue | ✅ #607 `approved`; scope = issue + user priorities (server path first) |
| I. Real-time audio safety | ✅ no engine/audio-thread code; tools reuse the MCP dispatch path |
| II. Boundary discipline | ✅ no C ABI change, no JUCE |
| III. Licensing hygiene | ✅ SPDX on new files; no new package for slices 1–4; slice 5 rows for llama.cpp + Qwen2.5 (Apache-2.0) |
| IV. Verification gate | ✅ `--assistant-model` joins the full smoke run |
| V. One logical change per PR | ⚠️ one PR closes #607 (user's choice, Q2); kept reviewable as commits per slice and per tool group's safety classification |
| VI. Docs in sync | ✅ CHANGELOG, FEATURES.md, manual page EN + RU |
| VII. Spec-first | ✅ |
| VIII. Safety rules not weakened | ✅ |

Post-design re-check: unchanged — no engine surface, no new package before slice 5.

## Project Structure

### Documentation (this feature)

```text
specs/124-assistant-model/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/
│   ├── model-servers.md   # Ollama + OpenAI-compatible subset, IChatModel port
│   ├── tools.md           # ToolSafety, ToolCatalog, executor, undo, find_tools
│   └── ui.md              # Preferences page, picker, chats, tool steps, confirmation
├── checklists/requirements.md
└── tasks.md               # /speckit-tasks
```

### Source Code

```text
src/managed/Nota.Application/
├── Settings.cs                                   # + AssistantModel settings (data-model)
├── Localization/en.json                          # + assistant.model.*, prefs.assistant.*
└── Assistant/
    ├── Bm25Index.cs                              # extracted from ManualSearch (no behaviour change)
    ├── ManualSearch.cs                           # uses Bm25Index
    ├── Conversation.cs                           # ChatItem kinds, session binding
    └── Model/
        ├── IChatModel.cs · ModelInfo.cs · ChatDelta.cs     # port (contracts/model-servers.md)
        ├── ModelResponder.cs                     # IAssistantResponder: turn loop, fallback, limits
        ├── GroundedPrompt.cs                     # sections → system message; citations → links (R7)
        ├── ContextBudget.cs                      # estimate + compaction (R8)
        ├── ChatSession.cs · IChatStore.cs        # data-model
        └── RemoteHost.cs                         # loopback test (R10)

src/managed/Nota.Infrastructure/
├── Ai/ModelServers/
│   ├── OllamaClient.cs
│   ├── OpenAiCompatibleClient.cs                 # SSE + tool-call fragment assembly
│   └── AddressNormalizer.cs
├── Assistant/ChatStore.cs                        # <DataDir>/assistant/chats, index.json
├── Persistence/ProjectService.cs                 # + uid in project.json
└── ModelStore/ModelCatalog.cs                    # slice 5: Assistant entry, llama-server runtime

src/managed/Nota.Mcp/
├── ToolSafety.cs                                 # attribute + enum
├── ToolCatalog.cs · ToolDescriptor.cs            # reflection → AIFunction (R3)
├── ToolSelector.cs                               # BM25 + e5 fusion, find_tools (R4)
├── ToolExecutor.cs · SchemaValidator.cs          # contracts/tools.md
├── NotaMcpServer.cs                              # publishes safety annotations
└── Tools/*.cs                                    # + [ToolSafety] on all 424 tools

src/managed/Nota.App/
├── Mcp/McpAppServices.cs                         # RegisterToolServices shared by server + catalog
├── PreferencesWindow.Assistant.cs                # new page
├── MainWindow.Commands.cs                        # Undo/Redo cancel a running turn (R6)
└── Assistant/
    ├── AssistantView.cs                          # picker, chats, Ask/Act, Stop, streaming
    ├── ToolStepView.cs · ConfirmationCard.cs
    ├── AssistantUndoScope.cs
    └── BundledRuntime.cs                         # slice 5: llama-server process lifecycle

tests/Nota.SmokeTest/
├── AssistantModelTests.cs                        # --assistant-model
├── FakeModelServer.cs                            # HttpListener, both protocols, scripted
├── AssistantModelEval.cs + Fixtures/assistant-tasks.json   # --assistant-model-eval
└── Program.cs                                    # flags + full run
```

**Structure Decision**: protocol-free logic (turn loop, grounding, budget, chat model) in
`Nota.Application` so the smoke test drives it with a fake `IChatModel`; HTTP and files in
`Nota.Infrastructure`; tool reflection, selection and execution in `Nota.Mcp` next to the tools
they describe (it already references Application, not Avalonia); Avalonia-only code in
`Nota.App`.

## Phasing (one branch, one PR — commits per slice)

1. **Server connection & picker** (US1) — port, two clients, address/loopback, SecretStore key,
   Preferences ▸ Assistant, panel model picker, tool-support detection. *Ends with: pick a model
   from Ollama / LM Studio.*
2. **Grounded answers** (US2) — `ModelResponder`, `GroundedPrompt`, streaming + Stop, fallback,
   limits; chat sessions, store, project `uid`, chats list, history, compaction (FR-025–027).
3. **Tool safety classification** — attribute, annotations, test; classify 424 tools (commits per
   tool group).
4. **Acting** (US3) — catalog + parity test, `Bm25Index` extraction, selector + `find_tools`,
   executor + schema validation, tool steps, confirmation card, undo scope, Ask/Act, recording
   guard, call caps.
5. **Bundled model** (US4) — benchmark llama-server vs onnxruntime-genai (R11), runtime download,
   process lifecycle and idle unload, Assistant entry with Qwen2.5 0.5B/1.5B, add GGUF / URL,
   remove; licence rows.
6. **Docs & polish** — CHANGELOG, FEATURES.md, manual page (nota-docs), screenshots, RU strings,
   eval run on a mid-size model (SC-003/004), `scripts/build.sh`.

## Spec adjustment from research

R6: hand edits made *while* a request is running join that request's Undo step (the engine's
snapshot undo can't separate interleaved edits); the spec's edge case is updated accordingly and
the panel shows a working bar saying Undo stops the assistant.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| One PR covers four user stories and a 424-tool classification | User chose one PR closing #607 (clarification Q2) | Separate PRs were offered and declined; mitigated by commits per slice / tool group |
