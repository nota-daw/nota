# Feature Specification: Assistant model — answers and actions through a language model

**Feature Branch**: `feat/assistant-model`

**Created**: 2026-12-05

**Status**: Draft

## Clarifications

### Session 2026-12-05

- Q: Are remote model servers allowed, given the issue's "no data leaving the computer"? → A: yes, any address; Nota marks whether the address is on this computer and asks once for confirmation before the first request to an address that isn't.
- Q: Does the bundled-model slice (runtime, default Qwen2.5, GGUF) stay in this spec or get its own? → A: it stays here as the last slice, same branch and pull request, which closes #607.
- Q: Does the model see earlier messages of the conversation? → A: yes, like ordinary agent chats — the whole chat session (questions, replies, tool calls and results) is the model's context; a new chat session starts with an empty history; when the context fills up, the oldest turns are compacted.
- Q: Are chat sessions saved between restarts, with a list of past chats? → A: yes, per project — the open project's chats are listed and kept on this computer next to the project's identity, never inside the project file.
- Q: How are destructive tool calls confirmed? → A: Allow / Allow for this request / Deny; the "for this request" permission ends with the request, and there is no per-chat or global permission.
- Q: Where are the server and model chosen? → A: the connection (source, address, key, model list) in Preferences ▸ Assistant; a quick model picker in the panel header.
- Q: Is there a switch that stops the assistant from changing the project? → A: yes, an Ask / Act switch in the input box, Act by default; Ask offers read-only tools only.

**Input**: Issue [#607](https://github.com/nota-daw/nota/issues/607) (approved) "Assistant: a
local AI model that answers from the manual and works in Nota through its MCP tools; bring
your own model". The Assistant panel from [#606](https://github.com/nota-daw/nota/issues/606)
(spec [098](../098-assistant-panel/spec.md)) gets a language model behind it that answers
questions grounded in the manual and acts in the project through the same tools Nota exposes
over MCP. Priorities set for this iteration: **(1)** first-class support for a model server the
user already runs — Ollama and any OpenAI-compatible server (LM Studio, llama-server, …) —
configured by address and an optional key; **(2)** the list of models fetched from that server
so the user picks one instead of typing a name. The bundled runtime, the default Qwen2.5 model
in the model store and adding a GGUF file come after the server path.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md),
spec [098 Assistant panel](../098-assistant-panel/spec.md), spec 096 (key-action catalog).

**Where things stand today**: the Assistant panel (spec 098) answers every question by
quoting 2–3 manual sections found by its search (words, plus meaning when the manual-search
model is installed), with Show me walkthroughs; it writes no text of its own and cannot change
the project. Nota hosts an MCP server (`Nota.Mcp`, ~28 tool groups, about 400 tools) that an
external client can use to edit the project; those tools already run inside the app process,
and the engine supports grouping edits into a single Undo step. The AI model store
(Separate Stems, Convert to MIDI, manual search) downloads pinned models on demand. Nothing in
Nota talks to a language model today.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Connect my own model server and pick a model (Priority: P1)

I already run Ollama (or LM Studio) on my computer. In the Assistant settings I choose the
server kind, keep the suggested address (or type another one, plus a key if my server needs
one), press Connect, and Nota shows the models that server has. I pick one from the list and
the panel says the model is active.

**Why this priority**: nothing else in this feature works without a model, and a server the
user already runs is the fastest way to get one — no download, no new runtime in Nota.

**Independent Test**: with Ollama running and two models pulled, and with an
OpenAI-compatible server running one model, connect to each, check the list matches what the
server reports, pick a model, restart Nota and check the choice is kept.

**Acceptance Scenarios**:

1. **Given** Preferences ▸ Assistant, **When** I choose Ollama, **Then** the address is
   pre-filled with Ollama's usual local address; choosing OpenAI-compatible pre-fills nothing
   but shows examples (LM Studio, llama-server).
2. **Given** a reachable server, **When** I press Connect (or Refresh), **Then** within a few
   seconds a list shows every model the server reports, by name, with size and family where
   the server gives them, and I can pick one.
3. **Given** I picked a model, **When** I close and reopen Nota, **Then** the same server and
   model are active and the panel header shows the model's name.
4. **Given** the server is not running or the address is wrong, **When** I press Connect,
   **Then** a plain message says the server could not be reached at that address (or refused
   the key), and nothing else changes.
5. **Given** the server reports no models, **When** the list loads, **Then** it says so and,
   for Ollama, tells me how to get one (pull a model).
6. **Given** a model is active, **When** I choose "Search only (no model)", **Then** the panel
   goes back to manual quotes exactly as in spec 098.
7. **Given** a connected server, **When** I open the model picker in the panel header,
   **Then** it lists that server's models and *Search only*, and picking one switches the
   model for the next request without opening Preferences.

---

### User Story 2 - Ask a question, get a written answer grounded in the manual (Priority: P1)

With a model connected, I ask "how do I sidechain the bass to the kick" and get a short
answer in my own language, written by the model from the manual sections the search found,
with links to those sections and Show me where they have it. The answer never names a control
the manual doesn't.

**Why this priority**: it is the first visible gain over the search-only panel and needs no
access to the project.

**Independent Test**: with a model connected, ask the 40 questions from spec 098's SC-001 set;
check each answer cites the sections it used, offers Show me only from those sections, and
falls back to plain quotes when the model is stopped mid-way.

**Acceptance Scenarios**:

1. **Given** a connected model, **When** I ask a question, **Then** the reply streams in as it
   is written, in the language of my question, and ends with links to the manual sections it
   was based on.
2. **Given** the sections the search found carry Show me steps, **When** the answer is about
   them, **Then** the reply carries Show me for those sections only; the model cannot add
   steps or anchors of its own.
3. **Given** the search found nothing relevant, **When** I ask, **Then** the reply says the
   manual doesn't cover it rather than inventing an answer.
4. **Given** the model is slow, unreachable, errors or returns nothing usable, **When** the
   time limit passes or the failure happens, **Then** the panel shows the search-only reply
   from spec 098 with a short note that the model didn't answer.
5. **Given** a reply is streaming, **When** I press Stop, **Then** it stops, keeps what was
   written, and the input is ready.

---

### User Story 3 - Tell it what to do in the project (Priority: P2)

I type "add a compressor to the bass and sidechain it from the kick". The assistant calls
Nota's tools — each call shows in the chat as a collapsible step with its name, arguments and
result — and when it's done the project has the change. One Undo takes the whole action back.
Before anything that deletes or overwrites, it asks me in the chat.

**Why this priority**: acting in the project is the second half of the issue; it needs a model
that can call tools, so it follows answering.

**Independent Test**: on a fixed demo project and a fixed task set (add device, set parameter,
rename track, lengthen a section, mute/solo, delete a clip), run each task with a
tool-capable model; check the project state after each, that one Undo restores it, and that
destructive tasks ask first.

**Acceptance Scenarios**:

1. **Given** a tool-capable model is active, **When** I ask for a change, **Then** before the
   turn Nota picks the 10–15 tools whose descriptions best match the request and offers only
   those; the model's calls are checked against each tool's schema before they run.
2. **Given** the model calls tools, **When** each call runs, **Then** the chat shows a step,
   collapsed by default, with the tool name, its arguments and its result or error.
3. **Given** a request finished after several tool calls, **When** I press Undo once, **Then**
   every change from that request is undone together; Redo redoes it together.
4. **Given** the model calls a tool that deletes or overwrites (tracks, clips, devices, files,
   export), **When** the call is reached, **Then** the chat asks me to Allow, Allow for
   this request, or Deny it, showing what will be affected; Deny tells the model it was
   refused and nothing changes; Allow for this request lets the request's later destructive
   calls run without asking, and the next request asks again.
5. **Given** a model that does not support tool calls, **When** I ask for a change, **Then**
   the reply answers from the manual and says this model can't act in the project.
6. **Given** recording is in progress, **When** I send any message, **Then** the panel answers
   search-only and runs no tools, saying why.
7. **Given** a tool call fails or the arguments don't match its schema, **When** that happens,
   **Then** the error is shown in the step, the model gets the error and can try again, up to
   a fixed number of attempts per request.
8. **Given** the switch under the input is set to Ask, **When** I ask for a change, **Then**
   no tool that changes anything is offered or run, the model may still read the project, and
   the reply tells me to switch to Act.

---

### User Story 4 - A model bundled with Nota, no server needed (Priority: P3)

I don't run any model server. In the model store an **Assistant** entry offers a small
default model sized for my computer; after the download the assistant works with nothing else
installed. I can also add a GGUF file I already have, or a download URL.

**Why this priority**: the issue's "ordinary laptop, no account" promise; it needs a runtime
choice backed by a benchmark, so it comes after the server path, which proves the rest.

**Independent Test**: on a machine with no model server, install the default model from the
store, ask a question and run one action; add a custom GGUF, make it active, remove it and
check its files are gone.

**Acceptance Scenarios**:

1. **Given** the model store, **When** I open it, **Then** an Assistant entry shows the default
   model (Qwen2.5-Instruct, 4-bit: 1.5B on machines with at least 8 GB of memory, 0.5B
   otherwise) with its size and licence.
2. **Given** I add a GGUF file or a URL (with an optional checksum), **When** it is added,
   **Then** it appears with its size and licence (or "unknown licence"), can be made active,
   and Remove deletes its files.
3. **Given** a bundled model is active and idle for a while, **When** the idle time passes,
   **Then** it is unloaded from memory and loads again on the next question.

### Edge Cases

- The server is remote (another machine, or a cloud provider that speaks the OpenAI protocol):
  see FR-006 on what Nota allows and how it says so.
- The server needs a key and the key is wrong or expired — the connect step says the server
  refused the key; the key is never shown back in full.
- The chosen model disappears from the server (deleted, renamed) — the next question falls
  back to search-only and the settings ask me to pick again.
- The server list is very long (hundreds of models on an OpenAI-compatible gateway) — the
  picker is searchable.
- The model answers in the wrong language or ignores the manual — the answer still carries
  only links and Show me taken from the found sections; nothing from the model becomes a link
  or anchor.
- The model asks to call a tool it wasn't offered, or invents one — the call is refused and
  reported to the model as an error.
- The model loops on tool calls — the request stops after a fixed number of calls and says so;
  the changes made so far stay as one Undo step.
- The user edits the project by hand while a request is running — the request keeps running and
  the hand edit joins the request's Undo step (plan R6); the panel shows that the assistant is
  editing and that Undo stops it. Pressing Undo or Redo while a request runs stops the request
  first, then undoes the whole request.
- The user closes the panel or the project while a request runs — the request is cancelled,
  and changes already made stay as one Undo step.
- The answer is very long — it is shown in full; the time limit applies to waiting for the
  first output, not to the length.
- A saved chat session is reopened after the project changed by hand — the model sees the
  old conversation but learns the current state only by calling tools; old tool results are not
  treated as current.
- The project is moved or renamed on disk — its chats stay attached to it.
- The audio engine is under load while the model answers — audio has priority; the assistant
  may be slow but never causes dropouts.

## Requirements *(mandatory)*

### Functional Requirements

**Model source and settings**

- **FR-001**: The Assistant MUST offer these model sources: *Search only (no model)* — the
  default, spec 098's behaviour; *Ollama*; *OpenAI-compatible server*; and, in a later slice
  (User Story 4), *Bundled model*.
- **FR-002**: For Ollama and OpenAI-compatible servers the user MUST be able to set the
  server's address and, optionally, a key; Ollama's address MUST be pre-filled with its usual
  local address.
- **FR-003**: Nota MUST fetch the list of models the server has, on Connect and on Refresh,
  and let the user pick one from it; where the server gives size, family, quantisation or
  context length, the list MUST show them. The list MUST be searchable when it is long. When
  the server can't list its models, the user MUST be able to type a model name instead.
- **FR-003a**: The connection — source, address, key, Connect / Refresh and the full model
  list — MUST live in Preferences ▸ Assistant. The panel header MUST carry a model picker
  listing the connected server's models plus *Search only*, so the user switches models
  without leaving the panel; it shows the active model's name, and when no server is
  configured it offers a link to Preferences ▸ Assistant.
- **FR-004**: Nota MUST report, per chosen model, whether it can call tools; when the server
  doesn't say, Nota MUST find out from the first attempt and remember the answer for that
  model.
- **FR-005**: The chosen source, address and model MUST persist across restarts. The key MUST
  be stored in the operating system's credential store (not in plain settings files) and MUST
  never be shown back in full, written to logs, or sent anywhere but the configured server.
- **FR-006**: Nota MUST say clearly, next to the address, whether it points at this computer
  or somewhere else, and MUST ask once for confirmation before the first request to an address
  that is not on this computer, stating that questions, manual sections and project details
  will be sent there. Any address is allowed — this computer, another machine on the network,
  or a cloud provider that speaks the OpenAI protocol; the confirmation is asked again when the
  address changes to another host that is not on this computer.
- **FR-007**: Connecting, listing models and every model request MUST time out with a plain
  message (no frozen UI), and MUST be cancellable.

**Answers**

- **FR-008**: For a question, Nota MUST first run spec 098's search, then give the model only
  the found sections, the question and fixed instructions; the model MUST be told to answer
  only from those sections and in the question's language.
- **FR-009**: The reply MUST be text plus links and Show me taken from the found sections
  only; any link, anchor or `nota:` action written by the model itself MUST be dropped
  (rendered as plain text).
- **FR-010**: The reply MUST stream into the panel as it is written and MUST be stoppable.
- **FR-011**: The reply MUST fall back to spec 098's search-only reply, with a short note, when
  the model is unreachable, errors, produces nothing usable, or gives no first output within
  the time limit. The panel MUST always give a reply.

**Acting through tools**

- **FR-012**: The assistant MUST call the same tool implementations the MCP server exposes,
  in-process, with no network server needed and whether or not the MCP server is enabled.
- **FR-013**: Before each turn, Nota MUST pick the 10–15 tools whose descriptions best match
  the request, using the same search as the manual, and offer only those to the model. A call
  to any other tool, or with arguments that don't match the tool's schema, MUST be refused
  without running and returned to the model as an error.
- **FR-014**: Each tool call MUST show in the chat as a step, collapsed by default, with the
  tool's name, arguments and result or error.
- **FR-015**: All changes from one request MUST form a single Undo step (and a single Redo
  step), named after the request.
- **FR-016**: Tools that delete or overwrite — removing tracks, clips, devices or other
  project content, overwriting or deleting files, exporting — MUST ask the user in the chat
  (Allow / Allow for this request / Deny, with what is affected) before they run. *Allow for
  this request* lets the remaining destructive calls of the same request run without asking
  and ends when the request ends; there is no wider permission (per chat or global). The list of such tools MUST be kept
  with the tools themselves and checked by a test so a new destructive tool can't be added
  without it.
- **FR-016a**: The input box MUST carry an Ask / Act switch, Act by default, remembered per
  chat session. In Ask only read-only tools (ones that change neither the project, the
  transport, settings nor files) are offered; a request that needs a change gets an answer
  saying to switch to Act. Which tools are read-only MUST be kept with the tools and checked by
  the same test as FR-016.
- **FR-017**: One request MUST stop after a fixed maximum of tool calls and a fixed number of
  failed attempts, saying so in the chat.
- **FR-018**: While recording, the panel MUST run search-only and MUST NOT run tools or ask
  the model to.
- **FR-019**: Closing the panel, closing the project, or pressing Stop MUST cancel the running
  request; changes already made stay together as one Undo step.

**Bundled model (later slice, User Story 4)**

- **FR-020**: The model store MUST gain an Assistant entry with a default model —
  Qwen2.5-Instruct, 4-bit, Apache-2.0: 1.5B on machines with at least 8 GB of memory, 0.5B
  otherwise — pinned by address, checksum and size and hosted on Nota's model releases.
- **FR-021**: The user MUST be able to add a GGUF file or a URL with an optional checksum;
  the store MUST show each model's size, licence and which one is active, and removing a
  custom model MUST remove its files.
- **FR-022**: The runtime (llama.cpp or onnxruntime-genai) MUST be chosen in the plan of that
  slice after a benchmark on the slowest supported machines covering answer speed and tool-call
  accuracy on a fixed task set; it MUST run on low-priority threads with a capped thread count
  and unload the model after it sits idle.

**Quality**

- **FR-023**: Nothing in this feature MAY run on the audio thread or block the UI thread;
  model requests and tool selection run in the background.
- **FR-024**: All new text MUST be localised (English and Russian at least); new controls MUST
  be keyboard-reachable with accessible names and follow the style guide in every theme.
- **FR-025**: Chat sessions, including tool steps, MUST be saved per project on this computer —
  not inside the project file, so sharing a project never shares its chats — and survive a
  restart. The panel MUST list the open project's chat sessions (title from the first request,
  last activity), let the user reopen, rename and delete one, and open the most recent one
  with the project. Chats of a project not yet saved move with it when it is first saved; a
  project that is never saved loses them. This replaces spec 098's session-only conversation;
  in *Search only* mode the panel keeps spec 098's behaviour.
- **FR-026**: The model MUST receive the whole current chat session as context — earlier
  questions, replies, tool calls and their results — so follow-ups ("now make it louder")
  refer to what came before. The found sections and offered tools are recomputed each turn.
- **FR-027**: The user MUST be able to start a new chat session, which begins with an empty
  history for the model. When a session's history no longer fits the model's context, the
  oldest turns MUST be compacted (shortened into a summary) rather than failing, and the chat
  MUST show a quiet marker where that happened.

### Key Entities

- **Model source**: where answers come from — search only, Ollama, OpenAI-compatible server or
  bundled model; with address, optional key (by reference to the credential store) and whether
  the address is on this computer.
- **Model**: one model a source offers — name, and when known size, family, quantisation,
  context length, and whether it can call tools.
- **Chat session**: one conversation thread — its turns in order, plus any compacted summary
  of older turns; it is the model's whole memory. Belongs to one project; has a title and a
  last-activity time; saved on this computer, outside the project file.
- **Assistant turn**: one user request — the question, the found sections, the tools offered,
  the reply text, the tool steps, and the Undo step it produced.
- **Tool step**: one tool call — tool name, arguments, result or error, whether it needed
  confirmation and the user's answer.
- **Tool classification**: per tool, whether it is read-only and whether it is destructive
  (needs confirmation); kept with the tools.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user with Ollama running can go from opening the Assistant settings to
  getting a written answer in under 1 minute, without typing a model name.
- **SC-002**: The model list shows within 3 seconds of Connect for a local server.
- **SC-003**: For spec 098's 40-question set, 100% of replies contain only links and Show me
  from the sections the search found, and at least 90% are judged correct and in the
  question's language with a mid-size local model (7–8B class).
- **SC-004**: For a fixed task set of 20 project actions, a mid-size tool-capable local model
  completes at least 75%; in 100% of runs one Undo restores the project to its state before the
  request, and every destructive call asked first.
- **SC-005**: When the model server is stopped mid-conversation, the next reply still appears
  (search-only) within the time limit plus 1 second.
- **SC-006**: Playing a busy project while the assistant answers and runs tools causes no audio
  dropouts beyond what the same project produces with the panel closed.
- **SC-007**: The key never appears in settings files, logs or crash reports (checked by a
  test that searches them after connecting with a known key).

## Assumptions

- This feature is delivered in slices on one branch and one pull request that closes #607:
  User Stories 1–3 (server path, answers, tools) first; User Story 4 (bundled runtime, default
  model, GGUF) is the last slice of this spec, with its own plan section and benchmark.
- "OpenAI-compatible" means the chat-completions protocol with tool calling and the model-list
  call that LM Studio, llama-server, vLLM and Ollama itself provide; Ollama also gets its own
  source because its model list carries size and family and needs no key.
- Tool selection reuses spec 098's search over tool descriptions; better descriptions (#429)
  improve it but are not required.
- The chat UI, Markdown rendering, Show me and the conversation model from spec 098 are
  reused; this feature adds a reply source, tool steps and confirmations.
- Time limits (first output, per tool call) and the per-request call cap get concrete values in
  the plan; defaults are tuned for local models on modest hardware.
- No new third-party package is assumed for talking to servers (plain HTTP and JSON); if the
  plan picks one, it goes through the dependency policy.
- Project context beyond what tools return (e.g. a JSON snapshot of the project, #431) is out
  of scope; the model learns about the project by calling read-only tools.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned *(none for the server path; the runtime of User Story 4 gets a row)*
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) *(no engine change; tools go through the existing dispatch)*
- [ ] Managed/native crossings go through the pure C ABI in `nota_engine.h` only (AR-7); no JUCE outside `pluginhost/`
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` *(no engine change; a fake model server drives the answer and tool paths in tests)*
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
