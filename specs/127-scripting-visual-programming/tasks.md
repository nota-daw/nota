---

description: "Tasks for specs/127 — scripting, patches and custom devices"
---

# Tasks: Scripting, patches and custom devices

**Input**: Design documents from `specs/127-scripting-visual-programming/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md),
[mockup.html](mockup.html)

**Tests**: included. The constitution requires the smoke test to cover engine behaviour
changes (IV, Quality Gates), and the spec's success criteria are checked by smoke and
perf cases. Smoke cases follow the existing pattern: a `Run*()` that yields
`(ok, label)`, registered in `tests/Nota.SmokeTest/Program.cs`.

**Organization**: by user story, in priority order (P1: US1, US2, US4; P2: US3, US5;
P3: US6, US7, US8, US9). Each delivery step from plan.md § Delivery is one pull request and
ends with its own PR gates task. Formula boxes (FR-029, delivery step 5) are a phase between
US6 and US7, labelled [US7] because US7 scenario 5 accepts them.

**Before each pull request**: open or reference a GitHub issue for that step (constitution 0;
the user waived it for the spec only).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story from spec.md

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: projects, the dependency and the facts research marked "verify".

- [X] T001 Check Jint's current 4.x release and its licence file (expect BSD-2-Clause); record the version and the result in `specs/127-scripting-visual-programming/research.md` § R1
- [X] T002 [P] Check that ModelContextProtocol 2.1.0 sends `notifications/tools/list_changed` when `McpServerOptions.ToolCollection` changes at runtime; record the result (or the fallback) in `research.md` § R7
- [X] T003 [P] Check for an AvaloniaEdit release that supports Avalonia 12 (licence MIT); record the choice (AvaloniaEdit or the TextBox fallback) in `research.md` § R9
- [X] T004 Create `src/managed/Nota.Scripting/Nota.Scripting.csproj` (net10.0, references `Nota.Application` and `Nota.Mcp`, `PackageReference` Jint at the T001 version), add it to `Nota.sln`, and reference it from `src/managed/Nota.App/Nota.App.csproj` and `tests/Nota.SmokeTest`
- [X] T005 Add the Jint row (and the AvaloniaEdit row if T003 picks it) to `LICENSES/third-party.md`
- [X] T006 [P] Create `tests/Nota.SmokeTest/ScriptingTests.cs` with an empty `RunAll()` and register it in `tests/Nota.SmokeTest/Program.cs`

---

## Phase 2: Foundational (blocks US1, US2, US4)

**Purpose**: the item model, storage, the catalogue seam and undo cancel.

**⚠️ No Level 1 story work starts until this phase is done.**

- [X] T007 Add `nota_engine_undo_group_cancel` to `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` and implement it in the engine's undo module: close the innermost group and restore the structure snapshot and gesture values taken at the OUTERMOST open begin, leaving no undo or redo entry (contracts/c-abi.md § Undo, research R4)
- [X] T008 Expose `CancelUndoGroup()` on `IAudioEngine` in `src/managed/Nota.Application/Engine/IAudioEngine.cs` and its P/Invoke implementation in `src/managed/Nota.Infrastructure`
- [X] T009 [P] Smoke case `UndoCancelTests.Run()` in `tests/Nota.SmokeTest/UndoCancelTests.cs`: nested groups, add a track + notes + a parameter gesture, then cancel → state equal to before, `can_undo`/`can_redo` unchanged
- [X] T010 [P] Create `ScriptItem`, `ToolDeclaration`, `ToolParam`, `Draft` and `ScriptTrustState` in `src/managed/Nota.Scripting/Model/` per data-model.md: `name` "1–48 chars", unique among user tools case-insensitive; `slug` "`[a-z0-9_]+`", MCP name `user_<slug>`, never equal to a built-in operation; `description` "≤ 400 chars"; `params` "≤ 16"; `can` read | change | destroy; `id` a GUID stable across rename, export and import
- [X] T011 [P] Create `IUserToolSource` and `UserToolInfo` (name, description, schema JSON, safety) in `src/managed/Nota.Mcp/IUserToolSource.cs` (research R7)
- [X] T012 Create `ScriptLibrary` in `src/managed/Nota.Scripting/Library/ScriptLibrary.cs`: load, save and delete items under `NotaPaths.SubDir("scripting")/library` (`<id>.js`, `<id>.tool.json`, `<id>.patch.json`), and raise `Changed`
- [X] T013 Add `ProjectDocument.Scripting` (items: id, kind, file, fingerprint, enabled, listeners with `onStop`), bump `CurrentFormatVersion` to 38 with an empty v37→v38 migration, and write and read the bundle's `scripting/` folder in `src/managed/Nota.Infrastructure/Persistence/ProjectModel.cs`, `ProjectService.cs`, `ProjectMigrations.cs` and `BundleContent.cs` (research R18)
- [X] T014 [P] Smoke case in `tests/Nota.SmokeTest/BundleContentTests.cs`: a v38 project with two embedded scripts round-trips; a v37 file opens with `Scripting == null`

**Checkpoint**: items can be stored in the library and in projects; undo can be cancelled.

---

## Phase 3: User Story 1 — Write and run a script (P1) 🎯 MVP

**Goal**: a script in the Scripts panel calls catalogue operations; one run is one undo step; errors and limits revert it.

**Independent test**: quickstart.md step 1 rows 1–3.

### Tests for US1

- [X] T015 [P] [US1] Smoke case `ScriptingTests.RunCatalogParity()`: for one operation per tool group in `ToolCatalog`, call it through MCP-style `AIFunction` and through a script, and compare the results (SC-002, US1-4)
- [X] T016 [P] [US1] Smoke case `ScriptingTests.RunUndoAndRevert()`: a transpose script on two clips is one Undo; a throwing script on line 7 leaves the project and history unchanged and reports line 7 (US1-1, US1-2)
- [X] T017 [P] [US1] Smoke case `ScriptingTests.RunLimits()`: `while(true){}` stops within 2.5 s with a `LimitError` naming "time"; the memory, statement and recursion limits each fire and revert (FR-006, SC-004)

### Implementation for US1

- [X] T018 [US1] Create `ScriptLimits` in `src/managed/Nota.Scripting/Runtime/ScriptLimits.cs` with the research R6 values: one-shot 2 s / 10 M statements / 64 MB / recursion 256; listener 50 ms / 500 k / 16 MB; tool call depth 8
- [X] T019 [US1] Create `ScriptHost` in `src/managed/Nota.Scripting/Runtime/ScriptHost.cs`: one worker thread with a FIFO queue, one run at a time, a fresh Jint `Engine` per run with `ScriptLimits` and no CLR access, `Prepared<Script>` caching by fingerprint, `Stop()` by cancellation token (research R1, R2)
- [X] T020 [US1] Create `CatalogBridge` in `src/managed/Nota.Scripting/Runtime/CatalogBridge.cs`: a `nota` host object over `ToolCatalog` (`JSON.stringify` → `AIFunctionArguments` → `AIFunction.InvokeAsync` → `JSON.parse`), plus `nota.list()` and `nota.describe(name)`; tool errors become `NotaError` with `.tool` (contracts/script-api.md, research R3)
- [X] T021 [US1] Create `EditJournal` in `src/managed/Nota.Scripting/Runtime/EditJournal.cs`: before the first write in a run to a setter that engine undo does not cover (mute, solo, sends, bypass, transport — a table keyed by catalogue tool name), read and keep the old value, and write it back on `Revert()` (research R4)
- [X] T022 [US1] Create `RunTransaction` in `src/managed/Nota.Scripting/Runtime/RunTransaction.cs`: `BeginUndoGroup` on the UI thread before the first change, `EndUndoGroup` on success, `CancelUndoGroup` + `EditJournal.Revert()` on an error, a limit or Stop (FR-004)
- [X] T023 [US1] Add the script globals `log`, `warn`, `clamp`, `jitter`, `seed` to `src/managed/Nota.Scripting/Runtime/ScriptGlobals.cs`, with no `sleep`, timers, `require` or `fetch` (contracts/script-api.md § Console and helpers)
- [X] T024 [US1] Ask once per panel run before its first destroying call, reusing the Assistant's confirmation card, in `src/managed/Nota.Scripting/Runtime/CatalogBridge.cs` and `src/managed/Nota.App/Scripting/ScriptConfirm.cs` (contracts/script-api.md § Safety ceiling)
- [X] T025 [P] [US1] Build the code editor control from the T003 decision in `src/managed/Nota.App/Scripting/CodeEditor.cs`: Geist Mono; syntax by weight and ink only (keywords 600 ink 1, catalogue calls 600 heading ink, strings muted, comments ink 3); line numbers; an error-line mark; completion of `nota.*` names and parameters from `ToolCatalog` (research R9, R10)
- [X] T026 [US1] Build the Scripts tab in `src/managed/Nota.App/Scripting/ScriptsPanel.cs` (+ `.List.cs`, `.Console.cs`): the item list (In this project / Library, search, Import…/Export… placeholders), the editor header with Run/Stop, the console with time, a run summary ("ran in N ms · 1 undo step") and red errors with the line number, and the status line — per mockup.html § 1 and DESIGN.md
- [X] T027 [US1] Add the Scripts tab to the detail panel's toolbar (Devices · Pattern · Clip · Scripts) and New script in `src/managed/Nota.App/MainWindow.Detail.cs`
- [X] T028 [US1] Record "Geist Mono in the Scripts editor and formula boxes" as an accepted exception in `DESIGN.md` § Accepted exceptions and add it to the `RunType` allow-list in `tests/Nota.SmokeTest/` (research R10)
- [X] T029 [US1] Stop and revert a running script before the project closes or Nota quits, in `src/managed/Nota.App/MainWindow.Files.cs` (spec § Edge Cases)

**Checkpoint**: US1 works alone: write, run, undo, see errors.

---

## Phase 4: User Story 2 — Make your own tool (P1)

**Goal**: a script declares `tool({...})` and is published to the palette, keys, MIDI, MCP and the Assistant; the AI can write drafts.

**Independent test**: quickstart.md step 1 rows 4 and 6.

### Tests for US2

- [X] T030 [P] [US2] Smoke case `ScriptingTests.RunUserToolPublish()`: save "Double tempo" → `IUserToolSource.Tools` has `user_double_tempo` with schema and safety; the MCP server's tool collection holds it within 2 s; editing the description updates it; a clashing name is refused (SC-003, US2-4, US2-6)
- [X] T031 [P] [US2] Smoke case `ScriptingTests.RunDrafts()`: `draft_user_tool` creates a draft that is not in `Tools` and not callable; Allow promotes it; no `ScriptTools` operation can allow, delete or change trust (FR-011a)

### Implementation for US2

- [X] T032 [US2] Parse and validate `tool({...})` and the parameter helpers (`number`, `int`, `percent`, `ms`, `yesNo`, `text`, `choice`, `track`, `clip`, `device`, `.describe`) by evaluating the declaration without calling `run`, in `src/managed/Nota.Scripting/Tools/UserToolDeclaration.cs`; produce JSON Schema per contracts/user-tools-mcp.md
- [X] T033 [US2] Create `UserToolRegistry : IUserToolSource` in `src/managed/Nota.Scripting/Tools/UserToolRegistry.cs`: allowed and enabled tools only; `InvokeAsync` runs the tool through `ScriptHost` with the tool's `can` as the safety ceiling and depth tracking (≤ 8, FR-011); `Changed` on save, rename, disable or delete
- [X] T034 [US2] Publish user tools in `src/managed/Nota.Mcp/NotaMcpServer.cs`: a `UserMcpTool : McpServerTool` per tool, added to and removed from `ToolCollection` on `Changed`, with `readOnlyHint`/`destructiveHint` from the declared safety and `(User tool)` appended to the description (research R7, the T002 result)
- [X] T035 [US2] Merge user tools into the Assistant's catalogue as group "User" in `src/managed/Nota.Mcp/Assistant/ToolCatalog.cs` and `ToolSelector.cs` (live view over `IUserToolSource`)
- [X] T036 [US2] Add `Register`/`Unregister` for `user.*` ids to `src/managed/Nota.Application/Palette/CommandRegistry.cs` and rebuild the palette's action set on `Changed` in `src/managed/Nota.App/MainWindow.Palette.cs`, under the heading "Your tools"
- [ ] T037 [US2] Palette parameter form for user tools with parameters (value bars, switches, choice, track picker; Enter runs; Cancel) in `src/managed/Nota.App/CommandPaletteView.cs` — mockup.html § 2
- [ ] T038 [US2] Add dynamic `user.<id>` key actions in category "Your tools" to `src/managed/Nota.Application/Input/KeyActionCatalog.cs`, keyed by the item's stable id, and list them in Preferences › Shortcuts (run the `nota-shortcuts` skill)
- [ ] T039 [US2] Append `MidiTargetKind.UserTool` in `src/managed/Nota.App/MidiLearn.cs`, store the tool id as a string in `midimap.json`, fire with defaults on a note or button, send a CC value scaled into the first number parameter, coalesce to at most one run per UI frame, and merge one gesture's runs into one undo step (research R8, US2-3)
- [X] T040 [US2] Tool inspector in `src/managed/Nota.App/Scripting/ToolInspector.cs`: Tool on/off, Name, Description, Can (Read/Change/Destroy), Parameters table, Run from chips (Palette, shortcut, MIDI learn, MCP and Assistant) — mockup.html § 1, right column
- [X] T041 [US2] Create `ScriptTools` in `src/managed/Nota.Mcp/Tools/ScriptTools.cs`: `list_user_tools` (Read), `read_user_tool` (Read), `draft_user_tool` (Change), `draft_tool_patch` (Change; enabled in US5) through a `IScriptDrafts` seam implemented by `Nota.Scripting` (contracts/user-tools-mcp.md)
- [ ] T042 [US2] The draft bar and diff view in the editor (added and removed lines on `Success`/`Danger` washes, Discard, Allow; "Your allowed version keeps running until you allow this one") and the **draft** tag in the list, in `src/managed/Nota.App/Scripting/DraftBar.cs` and `CodeEditor.cs` — mockup.html § 1

**Checkpoint**: US1 and US2 work; a user tool is reachable from every entry point.

---

## Phase 5: User Story 4 — Safe by default (P1)

**Goal**: sandbox, safety ceilings and content-based trust.

**Independent test**: quickstart.md step 1 rows 5 and 7.

### Tests for US4

- [X] T043 [P] [US4] Smoke case `ScriptingTests.RunSandbox()`: `require`, `fetch`, `importNamespace`, `System`, `process` and timers do not exist; a `can: "read"` tool calling `set_tempo` throws and changes nothing (FR-015, US4-3, US4-5)
- [X] T044 [P] [US4] Smoke case `ScriptingTests.RunTrust()`: an embedded script with an unknown fingerprint loads off; Allow records it; editing in this Nota keeps trust; changing the file in the bundle outside Nota turns only that script off and the review has the diff (US4-1, US4-2, SC-006)

### Implementation for US4

- [X] T045 [US4] Create `Fingerprint` in `src/managed/Nota.Scripting/Trust/Fingerprint.cs`: SHA-256 over the UTF-8 source with normalised line ends plus the declaration JSON; for patches the canonical JSON with sorted keys and without `layout` (research R11)
- [X] T046 [US4] Create `TrustStore` in `src/managed/Nota.Scripting/Trust/TrustStore.cs`: `scripting/trust.json` `{fingerprint → {itemId, allowedAt}}` and `scripting/allowed/<fingerprint>` copies, machine-only and never written into a project or an export; saving in this Nota records the new fingerprint
- [X] T047 [US4] Gate every run, listener, publication and tool call on `TrustStore` (states `Untrusted` → Allow → `Allowed` ⇄ `Disabled`, data-model.md) in `ScriptHost`, `UserToolRegistry` and the project loader
- [ ] T048 [US4] The trust bar in `src/managed/Nota.App/Scripting/TrustBar.cs` ("This project carries code from outside this Nota: N scripts and M custom devices. They stay off until you allow them." · Review · Keep off · Allow) and a review dialog listing each item with its diff against the last allowed text — mockup.html § 1
- [X] T049 [US4] Enforce the safety ceiling per call (`ToolSafety.Of(name) ≤ run.Ceiling`), including nested user tools, in `src/managed/Nota.Scripting/Runtime/CatalogBridge.cs` (FR-010)
- [ ] T050 [US4] PR gates for delivery step 1 (US1 + US2 + US4): the Phase 13 closing tasks for this step, including CHANGELOG, FEATURES.md (`nota-features`), user docs (`nota-docs`) and shortcuts (`nota-shortcuts`)

**Checkpoint**: delivery step 1 is shippable — the MVP.

---

## Phase 6: User Story 3 — Scripts that react (P2)

**Goal**: listeners on transport, bars, sections, parameters, MIDI, selection and launches, with edits kept out of undo and Restore on stop.

**Independent test**: quickstart.md step 2.

### Tests for US3

- [ ] T051 [P] [US3] Smoke case `ScriptingTests.RunListeners()`: a bar listener logs 1–8 over 8 bars (offline-driven transport); one that throws three times turns itself off (US3-1, US3-3)
- [ ] T052 [P] [US3] Smoke case `ScriptingTests.RunRestoreOnStop()`: a section listener raises a send; on stop with Restore it is back and the undo history has no listener entries; with Keep it stays; a manual edit during playback becomes the restore value (US3-5, FR-013a)
- [ ] T053 [P] [US3] Smoke case `UndoCancelTests.RunHistorySuspend()`: structural and value edits under `history_suspend` push no step and move the baseline

### Implementation for US3

- [ ] T054 [US3] Add `nota_engine_history_suspend` / `nota_engine_history_resume` (nesting) to `nota_engine.h` and the engine's undo module, and `SuspendHistory()`/`ResumeHistory()` to `IAudioEngine` and Infrastructure (contracts/c-abi.md, research R5)
- [ ] T055 [US3] Create `EventHub` in `src/managed/Nota.Scripting/Events/EventHub.cs`: `transportStart`, `transportStop`, `bar`, `beat`, `section`, `tempo`, `macro`, `param`, `midiNote`, `midiCc`, `selection`, `clipLaunch`, `sceneLaunch`, with the payloads of contracts/script-api.md, fed by the UI position timer, the MIDI drain in `src/managed/Nota.App/MidiLearn*.cs` and selection and launch events
- [ ] T056 [US3] Add `on(event, handler, options)` to the script globals and the `Listener` model (event, filter, handler, enabled, `onStop` "restore" (default) | "keep", runtime `failures`) in `src/managed/Nota.Scripting/Events/Listener.cs`
- [ ] T057 [US3] Listener runs in `ScriptHost`: listener limits, one run at a time per listener with only the latest waiting event kept, edits under history suspend, three failures in a row disable it with a console line
- [ ] T058 [US3] Extend `EditJournal` for Restore on stop: the first value each listener touched after transport start, written back under suspend on stop; a manual edit to a journalled target replaces the kept value
- [ ] T059 [US3] "Listens to" section in the tool inspector (event, filter, On stop: Restore/Keep, enabled) and list tags (`listens`) in `src/managed/Nota.App/Scripting/ToolInspector.cs`
- [ ] T060 [US3] Start listeners when a trusted project opens and stop them when it closes, in `src/managed/Nota.App/MainWindow.Files.cs` (US3-4)
- [ ] T061 [US3] Perf variant `ScriptingTests.RunListenerLoad()`: 20 beat listeners at 140 BPM for 10 minutes of offline-driven time, with zero xruns attributed (SC-005)
- [ ] T062 [US3] PR gates for delivery step 2 (Phase 13 closing tasks)

---

## Phase 7: User Story 5 — Draw a tool as a patch (P2)

**Goal**: the Patch editor builds tool patches that run in the Level 1 runtime.

**Independent test**: quickstart.md step 3.

### Tests for US5

- [ ] T063 [P] [US5] Smoke case `ScriptingTests.RunToolPatch()`: the "Alternate mute" patch (On bar start → If bar odd → set_track_mute) compiles, runs over 8 bars and mutes track 1 on odd bars; an incompatible wire is refused with a reason; Show as script returns JavaScript that does the same (US5-2, FR-020)

### Implementation for US5

- [ ] T064 [US5] Patch document model and JSON round-trip (format "nota.patch", `formatVersion` 1, blocks, wires, layout; unknown keys kept) in `src/managed/Nota.Scripting/Patches/PatchDocument.cs` (contracts/patch-format.md)
- [ ] T065 [US5] Tool-patch block catalogue (`event.*`, `op.<catalogue name>` generated from `ToolCatalog` schemas, `user.<slug>`, `logic.*`, `value.*`, `list.*`) with port types `event` and `value`, in `src/managed/Nota.Scripting/Patches/ToolBlocks.cs`
- [ ] T066 [US5] `ToolPatchCompiler` in `src/managed/Nota.Scripting/Patches/ToolPatchCompiler.cs`: type checks, lowering to the script IR run by `ScriptHost`, and printing that IR as read-only JavaScript (FR-020, research R12)
- [ ] T067 [US5] Patch editor window shell in `src/managed/Nota.App/Scripting/PatchEditorWindow.cs`: header (name, kind and origin; kind segments Tool / MIDI effect / Audio effect / Instrument; Show as script; Listening state), block browser with search and group counts, dotted board — mockup.html § 3
- [ ] T068 [US5] Board interactions in `src/managed/Nota.App/Scripting/PatchBoard.cs` (+ `.Wires.cs`, `.Boxes.cs`): drag from the browser, move boxes, wire from port to port with live type checking and a refusal tooltip, delete, select (orange outline), dashed event wires and solid value wires, port shapes (square event, diamond value, round audio, diamond control in Steel) — every edit undoable (FR-019)
- [ ] T069 [US5] Box rendering in `src/managed/Nota.App/Scripting/PatchBox.cs`: raised like a Modular node (corner 7, `Shadow.Card`), header 22 tinted by family (event orange wash 16 %, operation Steel 24 %, logic `DeviceHeader`, audio `Success` 22 %, control T6 24 %), 18-px rows with inline values, error highlight on a failing box (US5-3)
- [ ] T070 [US5] Enable `draft_tool_patch` in `ScriptTools` and open tool patches from the Scripts list (Script | Patch toggle)
- [ ] T071 [US5] PR gates for delivery step 3 (Phase 13 closing tasks)

---

## Phase 8: User Story 6 — Build a MIDI effect (P3)

**Goal**: the engine module `modules/patch`, the Patch MIDI effect kind, its card and Assistant drafting of device patches.

**Independent test**: quickstart.md steps 4–7, rows 1–2.

### Tests for US6

- [ ] T072 [P] [US6] Native self-tests in `src/native/nota.engine/modules/patch/src/PatchSelfTests.cpp` (run from the engine's `SelfTests`): compile errors (unknown block, type mismatch, an input with two wires, a cycle without `delay`, over the limits), an empty pass-through program
- [ ] T073 [P] [US6] Smoke case `PatchDeviceTests.RunMidiFifth()` in `tests/Nota.SmokeTest/PatchDeviceTests.cs`: "fifth up, half velocity, 1/16 later" at 120 BPM offline → the second note starts exactly 0.125 s × sr samples later (SC-008)
- [ ] T074 [P] [US6] Smoke case `PatchDeviceTests.RunMidiSwap()`: replace the program while a note is held → a note-off for the old program's notes; the new program within 1 s; parameter values carried over by id (US6-2, FR-023)

### Implementation for US6

- [ ] T075 [US6] Create the module `src/native/nota.engine/modules/patch/` (CMake target depending on `dsp` only, public `include/nota/patch/PatchApi.h` under 180 lines, private `src/`), add it to the module DAG in `ARCHITECTURE.md`
- [ ] T076 [US6] `BlockRegistry` and the block descriptor (ports, types, params, state size, kernels) in `modules/patch/src/blocks/BlockRegistry.{h,cpp}` — a registry, no `switch` factory (research R16)
- [ ] T077 [US6] Compiler in `modules/patch/src/compiler/` (`Parse.cpp`, `TypeCheck.cpp`, `Schedule.cpp`, `Lower.cpp`): parse the JSON (nlohmann/json, already a dependency), validate limits "512 blocks, 2,048 wires, 64 parameters, 1 MiB total block state", find cycles (each through `delay`), split block-rate and per-sample regions, assign buffer slots, allocate everything (research R12, R13)
- [ ] T078 [US6] `PatchProgram` and the VM in `modules/patch/src/vm/` (`Program.{h,cpp}`, `Execute.cpp`): run block-rate regions per block and per-sample regions per sample; no allocation, locks or I/O; time from `TransportInfo` only (AR-6, AR-9)
- [ ] T079 [P] [US6] MIDI and control blocks in `modules/patch/src/blocks/midi/` and `blocks/control/`, one file per family: note in/out, CC in/out, filter, transpose, scale, chord, delay (note value), repeat, random, counter, step sequence, clock/transport, LFO, math, compare, gate, value, parameter (research R16)
- [ ] T080 [US6] `PatchMidiEffect` host device in `modules/patch/src/devices/PatchMidiEffect{Params,Dsp,Device}.{h,cpp}`: current/next program swap through the command queue, note-offs for the old program's notes, parameters by slot (`paramCount()` = highest slot + 1), `getState`/`setState` = patch JSON + values, retire through the existing retire queue (research R13, R17)
- [ ] T081 [US6] Append `MidiEffectKind::Patch` in `modules/devices/include/nota/devices/DeviceIds.h`, register it in `modules/devices/src/Registration.cpp`, and follow the `nota-instrument` kind checklist on the C# side (`IAudioEngine` kind enums, palette device catalogue, browser)
- [ ] T082 [US6] C ABI in `modules/c_abi`: `nota_engine_patch_compile`, `_free`, `_set`, `_blocks_json` (buffer-sized), `_fault`, `_clear_fault`, `_set_trusted`, `_tap_read` (contracts/c-abi.md); P/Invoke and `IAudioEngine` wrappers in `src/managed/Nota.Infrastructure` and `Nota.Application`
- [ ] T083 [US6] Persist device patches as `patches/<id>.json` referenced from `DeviceDto.State` in `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs` and `BundleContent.cs`; a missing block loads the device bypassed and marked (spec § Edge Cases)
- [ ] T084 [US6] Device-patch mode of the Patch editor in `src/managed/Nota.App/Scripting/PatchEditorWindow.cs`: the browser from `nota_engine_patch_blocks_json` for the patch's kind, compile on confirm with errors on boxes and wires, swap with `patch_set`, a CPU chip from device telemetry — mockup.html § 4
- [ ] T085 [US6] `PatchDeviceCard` in `src/managed/Nota.App/Scripting/PatchDeviceCard.cs`: 700 × 260 through `BuildCardShell` (name · preset menu · "Patch · MIDI effect" tag · power), sections and controls from the patch's `card` (knob, slider, toggle, menu, number box, XY pad, meter, scope, label) using the existing kit; with no layout, 24-px knob rows; the bypassed look when untrusted (FR-025, research R17)
- [ ] T086 [US6] Card layout mode in the Patch editor (place controls, bind to parameters, sections) in `src/managed/Nota.App/Scripting/CardLayoutEditor.cs`
- [ ] T087 [US6] Device-patch trust: `patch_set_trusted` from `TrustStore` on load and Allow; the trust bar counts custom devices (FR-014)
- [ ] T088 [US6] `ScriptTools` for device patches: `list_patch_blocks`, `read_device_patch`, `check_patch` (Read), `draft_device_patch` (Change) — a new device is added bypassed as a draft, and an existing one keeps playing its allowed version until Allow (FR-021a, contracts/user-tools-mcp.md)
- [ ] T089 [US6] Run `clang-format -i` on every new or changed file under `src/native/nota.engine/`, and check `test_headers_compile`, `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` and `dev-asan`
- [ ] T090 [US6] PR gates for delivery step 4 (Phase 13 closing tasks)

---

## Phase 9: Formula boxes (FR-029, delivery step 5) — accepted by US7

**Goal**: the formula language compiled to bounded bytecode, in MIDI patches first and in each later kind as it lands.

**Independent test**: quickstart.md steps 4–7, row 4.

- [ ] T091 [P] [US7] Native self-tests in `modules/patch/src/formula/FormulaSelfTests.cpp`: the grammar of contracts/formula-language.md (U+2212 and `π` aliases), types, `state` arrays clamped at "4,096 elements per box", `for` "≤ 64 iterations", rejection of `while`/recursion/strings, errors with line and column (`Line 3, col 33: unknown name "phas"`)
- [ ] T092 [US7] Lexer and parser in `modules/patch/src/formula/{Lexer,Parser}.{h,cpp}`
- [ ] T093 [US7] Type checker and register-bytecode emitter in `modules/patch/src/formula/{Types,Emit}.{h,cpp}`: block-vectorised code for stateless formulas, per-sample (per-event for MIDI) code when `state` is used (research R15)
- [ ] T094 [US7] Bytecode interpreter in `modules/patch/src/formula/Interp.{h,cpp}` with the function set of the contract (`sin … noise()`, `emit` ≤ 16 per event), no allocation
- [ ] T095 [US7] The `formula` block in `modules/patch/src/blocks/FormulaBlock.cpp`: declared inputs and outputs, compile on confirm, keep the last good program on an error
- [ ] T096 [US7] The formula box in the Patch editor (Geist Mono text in a groove, the error line under it, `Line L, col C …` with "playing the last working version") in `src/managed/Nota.App/Scripting/PatchBox.Formula.cs` — mockup.html § 4
- [ ] T097 [US7] `clang-format -i`, then PR gates for delivery step 5 (Phase 13 closing tasks)

---

## Phase 10: User Story 7 — Build an audio effect (P3)

**Goal**: the Patch audio effect, its blocks, fault protection, latency and offline parity.

**Independent test**: quickstart.md steps 4–7, rows 3–7.

### Tests for US7

- [ ] T098 [P] [US7] Smoke case `PatchDeviceTests.RunTremolo()`: the contracts/patch-format.md example against a reference render within −90 dBFS; Depth automation followed; offline export equals real time (US7-1, US7-4, FR-027)
- [ ] T099 [P] [US7] Smoke case `PatchDeviceTests.RunNonFinite()`: `out = 1/0` → that block silent, fault 1, other tracks unchanged; clear_fault resumes (FR-026)
- [ ] T100 [P] [US7] Smoke case `PatchDeviceTests.RunDropoutBlame()`: a test-only block that spins past the period → one xrun, fault 2 from the next block, overrun reported; no bypass in offline render (FR-026, edge case)
- [ ] T101 [P] [US7] Smoke case `PatchDeviceTests.RunSwapClickFree()`: swapping a playing audio patch → the peak step at the swap is below −90 dBFS (SC-010)
- [ ] T102 [P] [US7] Perf case in `tests/perf/nota_perf.cpp`: a 50-block audio patch vs a comparable built-in effect, ratio ≤ 2.0 (SC-009)

### Implementation for US7

- [ ] T103 [P] [US7] Audio blocks in `modules/patch/src/blocks/audio/`, one file per family, wrapping `dsp/primitives`: in/out, gain, mix, pan, math, SVF, ladder, biquad, delay line, all-pass, waveshaper, envelope follower, LFO, oscillator, noise, sample and hold, `delay` (1 sample), meter tap, scope tap (research R16)
- [ ] T104 [US7] `PatchAudioEffect` host device in `modules/patch/src/devices/PatchAudioEffect{Params,Dsp,Device}.{h,cpp}`: a 10 ms crossfade swap, `ScopedNoDenormals`, a strided non-finite check with block silencing, `latencySamples()` from the program, taps into SPSC rings (research R13, R14)
- [ ] T105 [US7] Dropout blame in the engine render path (`modules/engine/src/core/` where xruns are counted): Patch hosts force `DeviceTelemetry` on; on an xrun, the patch device whose time in that block ≥ the overrun (on its own render thread under `AudioThreadPool`), the largest if several, gets fault 2 and bypasses from the next block; skipped in offline render (research R14)
- [ ] T106 [US7] Append `AudioEffectKind::Patch`, register it (allowed in rack chains), and follow the C# kind checklist (`nota-instrument`)
- [ ] T107 [US7] Card fault row and bypassed look in `PatchDeviceCard` ("Turned off: it made the engine miss a block at 2:14.3 (7.8 ms over). Other devices kept playing." · Open patch · Turn on; "non-finite" variant), scope and meter views fed by `nota_engine_patch_tap_read` — mockup.html § 4
- [ ] T108 [US7] Assistant drafting of audio patches through the existing `draft_device_patch` (block catalogue for `audioEffect`) and a smoke check that a drafted tremolo is silent until Allow (US7-6)
- [ ] T109 [US7] `clang-format -i` and the native gates, then PR gates for delivery step 6 (Phase 13 closing tasks)

---

## Phase 11: User Story 8 — Build an instrument (P3)

**Goal**: voice patches played polyphonically with stealing and MPE.

**Independent test**: quickstart.md steps 4–7, row 8.

- [ ] T110 [P] [US8] Smoke case `PatchDeviceTests.RunInstrumentVoices()`: 8 voices, an 8-note chord, then a 9th note steals as the built-ins do; MPE pitch moves only its note; a loaded sample is saved with the project (US8-1, US8-2, US8-3)
- [ ] T111 [P] [US8] Voice blocks in `modules/patch/src/blocks/voice/`: voice in (pitch, gate, velocity, MPE pitch, pressure, slide), ADSR envelope, sample player, voice out
- [ ] T112 [US8] `PatchInstrument` host in `modules/patch/src/devices/PatchInstrument{Params,Dsp,Device}.{h,cpp}` over `dsp/poly/PolyVoiceManager`: per-voice program state preallocated for `voices` "1–64", the engine's stealing rule, sample loading off the audio thread (FR-028)
- [ ] T113 [US8] Append `InstrumentKind::Patch`, register it, follow the C# kind checklist, and add Voices to the Patch editor header for instruments
- [ ] T114 [US8] `clang-format -i` and the native gates, then PR gates for delivery step 7 (Phase 13 closing tasks)

---

## Phase 12: User Story 9 — Keep and share (P3)

**Goal**: library browsing, embedding, export and import of every item kind.

**Independent test**: quickstart.md step 8.

- [ ] T115 [P] [US9] Smoke case `ScriptingTests.RunShare()`: export a device patch and a user tool, import them with an empty `NOTA_DATA_DIR` → `Untrusted` until Allow, then they behave the same; a project that embeds them opens with no library copy (SC-011, US9-3)
- [ ] T116 [US9] Export and import of single files (`.notatool`, `.notapatch`: item, metadata name/author/version/description, source) in `src/managed/Nota.Scripting/Library/ScriptExchange.cs`; wire Import…/Export… in the Scripts panel and the Patch editor (FR-032)
- [ ] T117 [US9] Embed every used tool, patch and device on save; on open, use the embedded copy when the library copy differs and offer "Update library" / "Update project" (never silently), in `src/managed/Nota.Scripting/Library/ScriptLibrary.cs` and the project loader (FR-031, US9-2)
- [ ] T118 [US9] List user tools, tool patches and custom devices in the browser (custom devices drag onto tracks like built-ins) in `src/managed/Nota.App/` browser providers and `src/managed/Nota.Presentation/PaletteProviders.cs` (FR-030)
- [ ] T119 [US9] PR gates for delivery step 8 (Phase 13 closing tasks below)

---

## Phase 13: Polish & cross-cutting concerns

- [ ] T120 [P] User docs (EN + RU) for Scripts, user tools, listeners, the Patch editor, formula boxes and custom devices via the `nota-docs` skill
- [ ] T121 [P] FEATURES.md entries for each step via the `nota-features` skill
- [ ] T122 Run every row of quickstart.md and record the results in the step's pull request
- [ ] T123 Run `/speckit-converge` and reach **Converged** before the last step's pull request

### Nota closing tasks (per delivery step — the PR gates)

- [ ] T124 Run `scripts/build-win.ps1` (or `scripts/build.sh` / `scripts/build-linux.sh`) until native + managed + smoke test are green
- [ ] T125 AGPL-3.0-only SPDX two-line header on every new source file
- [ ] T126 New dependency: Jint (and AvaloniaEdit if chosen) checked and listed in `LICENSES/third-party.md` in step 1; none in later steps → N/A
- [ ] T127 `CHANGELOG.md` `[Unreleased]` entry for each step
- [ ] T128 FEATURES.md (`nota-features`), docs (`nota-docs`) and shortcuts (`nota-shortcuts`, step 1) updated
- [ ] T129 Engine behaviour changes (undo cancel, history suspend, patch devices) covered by `tests/Nota.SmokeTest`
- [ ] T130 `clang-format -i` on every modified C/C++ file; `test_headers_compile`, strict warnings, `dev-asan` and clean `clangd` pass

---

## Dependencies & execution order

### Phases

- **Setup (1)** → **Foundational (2)** → US1 (3) → US2 (4) → US4 (5): delivery step 1, one pull request.
- **US3 (6)** needs step 1.
- **US5 (7)** needs step 1. It is independent of US3, but its event boxes use US3's `EventHub` to run, so do US3 first or stub events.
- **US6 (8)** needs the Patch editor shell from US5 (T067–T069).
- **Formula (9)** needs US6's compiler and VM.
- **US7 (10)** needs US6; formula boxes in audio patches need phase 9.
- **US8 (11)** needs US7.
- **US9 (12)**: export and import of scripts can come right after step 1; device parts need US6.
- **Polish (13)** runs with each step.

### Within a phase

Tests first (they fail), then models, runtime, publishing, UI, then the PR gates.

### Parallel opportunities

- Setup: T002, T003 and T006 in parallel with T001.
- Foundational: T009, T010, T011 and T014 in parallel once T007/T008 and T012/T013 are underway.
- US1: tests T015–T017 together; the editor control T025 beside the runtime T018–T024.
- US6: block families T079 in parallel with the compiler T077 once `BlockRegistry` (T076) exists.
- US7: audio blocks T103 beside the host T104; tests T098–T102 together.
- Delivery steps 2 (US3) and 3 (US5) can go in parallel in separate worktrees after step 1 (different files except `ScriptHost.cs` — coordinate on that file).

## Parallel example: User Story 1

```text
Task: "Smoke case ScriptingTests.RunCatalogParity()"           (T015)
Task: "Smoke case ScriptingTests.RunUndoAndRevert()"           (T016)
Task: "Smoke case ScriptingTests.RunLimits()"                  (T017)
Task: "Code editor control in src/managed/Nota.App/Scripting/CodeEditor.cs"  (T025)
```

## Implementation strategy

### MVP first

Setup → Foundational → US1 → US2 → US4 = delivery step 1. Stop and validate with
quickstart.md step 1: scripts, user tools in every entry point, drafts and trust. This alone
delivers "MCP, but with my own tools".

### Incremental delivery

Step 2 (listeners) → step 3 (tool patches) → step 4 (MIDI device patches) → step 5 (formulas)
→ step 6 (audio) → step 7 (instruments) → step 8 (sharing). Each is one pull request that
leaves the app shippable.

## Notes

- [P] = different files and no dependency on an unfinished task.
- Commit after each task or logical group; on `develop` by default, or a branch per step for a pull request (CLAUDE.md).
- Engine final gates apply to every task that edits `src/native/nota.engine/` or `tests/perf/`.
