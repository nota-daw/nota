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

**Organization**: by user story, in delivery order (plan.md § Delivery): step 1 (US1, US2,
US4, FR-005a), step 2 (US3), step 3 (US5), step 4 (US10 + US7: custom devices, the DSP
script, audio effects), step 5 (US6), step 6 (US8), step 7 (device patches, FR-029/FR-039),
step 8 (US9). Each step is one pull request and ends with its own PR gates task.

**Revised 2026-12-10** for the spec's Session 2026-12-10: tasks from T051 on were rewritten
and renumbered; T001–T050 keep their ids.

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
- [X] T027 [US1] Add the Scripts tab to the detail panel's toolbar (Devices · Pattern · Clip · Scripts) and New script in `src/managed/Nota.App/MainWindow.Detail.cs` — superseded by T051 (the panel moves beside the Assistant)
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
- [X] T037 [US2] Palette parameter form for user tools with parameters (value bars, switches, choice, track picker; Enter runs; Cancel) in `src/managed/Nota.App/CommandPaletteView.cs` — mockup.html § 2
- [X] T038 [US2] Add dynamic `user.<id>` key actions in category "Your tools" to `src/managed/Nota.Application/Input/KeyActionCatalog.cs`, keyed by the item's stable id, and list them in Preferences › Shortcuts (run the `nota-shortcuts` skill)
- [X] T039 [US2] Append `MidiTargetKind.UserTool` in `src/managed/Nota.App/MidiLearn.cs`, store the tool id as a string in `midimap.json`, fire with defaults on a note or button, send a CC value scaled into the first number parameter, coalesce to at most one run per UI frame, and merge one gesture's runs into one undo step (research R8, US2-3)
- [X] T040 [US2] Tool inspector in `src/managed/Nota.App/Scripting/ToolInspector.cs`: Tool on/off, Name, Description, Can (Read/Change/Destroy), Parameters table, Run from chips (Palette, shortcut, MIDI learn, MCP and Assistant) — mockup.html § 1, right column
- [X] T041 [US2] Create `ScriptTools` in `src/managed/Nota.Mcp/Tools/ScriptTools.cs`: `list_user_tools` (Read), `read_user_tool` (Read), `draft_user_tool` (Change), `draft_tool_patch` (Change; enabled in US5) through a `IScriptDrafts` seam implemented by `Nota.Scripting` (contracts/user-tools-mcp.md)
- [X] T042 [US2] The draft bar and diff view in the editor (added and removed lines on `Success`/`Danger` washes, Discard, Allow; "Your allowed version keeps running until you allow this one") and the **draft** tag in the list, in `src/managed/Nota.App/Scripting/DraftBar.cs` and `CodeEditor.cs` — mockup.html § 1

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
- [X] T048 [US4] The trust bar in `src/managed/Nota.App/Scripting/TrustBar.cs` ("This project carries code from outside this Nota: N scripts and M custom devices. They stay off until you allow them." · Review · Keep off · Allow) and a review dialog listing each item with its diff against the last allowed text — mockup.html § 1
- [X] T049 [US4] Enforce the safety ceiling per call (`ToolSafety.Of(name) ≤ run.Ceiling`), including nested user tools, in `src/managed/Nota.Scripting/Runtime/CatalogBridge.cs` (FR-010)
- [X] T050 [US4] PR gates for delivery step 1 (US1 + US2 + US4 + Phase 5b), after T051–T055: the Phase 13 closing tasks for this step, including CHANGELOG, FEATURES.md (`nota-features`, the panel's new place), user docs (`nota-docs`) and shortcuts (`nota-shortcuts`)

---

## Phase 5b: Scripts beside the Assistant (FR-005a, delivery step 1)

**Goal**: the Scripts panel lives in the right-hand area with the Assistant, both visible at once, and the Assistant knows what is open.

**Independent test**: quickstart.md step 1 row 8.

- [X] T051 [US1] Move the Scripts panel into the right-hand area in `src/managed/Nota.App/MainWindow.axaml` and `MainWindow.Scripts.cs`: the Assistant column becomes a two-row dock (Scripts · horizontal `GridSplitter` · Assistant), each shown independently, one alone takes the full height; a Scripts toggle beside `AssistantToggle` (a `Glyph`, sentence-case tooltip), a View menu item and a palette command; split ratio and column width kept in settings; remove `DetailScriptsBtn` and the detail-panel hosting from `MainWindow.axaml` and `MainWindow.Detail.cs` (research R21)
- [X] T052 [US1] Narrow layout of `src/managed/Nota.App/Scripting/ScriptsPanel.cs` for the side area: the item list becomes a picker with search above the editor, the tool inspector a collapsible section under it, the console stays at the bottom; minimum width 320 — per DESIGN.md
- [X] T053 [US1] `AssistantFocus` in `src/managed/Nota.App/Assistant/AssistantFocus.cs`: the focused script (and later device); one context line added to each Assistant request in `MainWindow.Assistant.cs`; `read_user_tool` without an id returns the focused item (research R21)
- [X] T054 [US2] When an Assistant draft targets the item open in the Scripts panel, show it at once with the draft bar and diff (with T042), without a list click
- [X] T055 [P] [US1] Smoke case `ScriptingTests.RunAssistantFocus()`: with a focused item the request context names it and `read_user_tool {}` returns it; with none it asks for an id

**Checkpoint**: delivery step 1 is shippable — the MVP.

---

## Phase 6: User Story 3 — Scripts that react (P2)

**Goal**: listeners on transport, bars, sections, parameters, MIDI, selection and launches, with edits kept out of undo and Restore on stop.

**Independent test**: quickstart.md step 2.

### Tests for US3

- [X] T056 [P] [US3] Smoke case `ScriptingTests.RunListeners()`: a bar listener logs 1–8 over 8 bars (offline-driven transport); one that throws three times turns itself off (US3-1, US3-3)
- [X] T057 [P] [US3] Smoke case `ScriptingTests.RunRestoreOnStop()`: a section listener raises a send; on stop with Restore it is back and the undo history has no listener entries; with Keep it stays; a manual edit during playback becomes the restore value (US3-5, FR-013a)
- [X] T058 [P] [US3] Smoke case `UndoCancelTests.RunHistorySuspend()`: structural and value edits under `history_suspend` push no step and move the baseline

### Implementation for US3

- [X] T059 [US3] Add `nota_engine_history_suspend` / `nota_engine_history_resume` (nesting) to `nota_engine.h` and the engine's undo module, and `SuspendHistory()`/`ResumeHistory()` to `IAudioEngine` and Infrastructure (contracts/c-abi.md, research R5)
- [X] T060 [US3] Create `EventHub` in `src/managed/Nota.Scripting/Events/EventHub.cs`: `transportStart`, `transportStop`, `bar`, `beat`, `section`, `tempo`, `macro`, `param`, `midiNote`, `midiCc`, `selection`, `clipLaunch`, `sceneLaunch`, with the payloads of contracts/script-api.md, fed by the UI position timer, the MIDI drain in `src/managed/Nota.App/MidiLearn*.cs` and selection and launch events
- [X] T061 [US3] Add `on(event, handler, options)` to the script globals and the `Listener` model (event, filter, handler, enabled, `onStop` "restore" (default) | "keep", runtime `failures`) in `src/managed/Nota.Scripting/Events/Listener.cs`
- [X] T062 [US3] Listener runs in `ScriptHost`: listener limits, one run at a time per listener with only the latest waiting event kept, edits under history suspend, three failures in a row disable it with a console line
- [X] T063 [US3] Extend `EditJournal` for Restore on stop: the first value each listener touched after transport start, written back under suspend on stop; a manual edit to a journalled target replaces the kept value
- [X] T064 [US3] "Listens to" section in the tool inspector (event, filter, On stop: Restore/Keep, enabled) and list tags (`listens`) in `src/managed/Nota.App/Scripting/ToolInspector.cs`
- [X] T065 [US3] Start listeners when a trusted project opens and stop them when it closes, in `src/managed/Nota.App/MainWindow.Files.cs` (US3-4)
- [X] T066 [US3] Perf variant `ScriptingTests.RunListenerLoad()`: 20 beat listeners at 140 BPM for 10 minutes of offline-driven time, with zero xruns attributed (SC-005)
- [X] T067 [US3] PR gates for delivery step 2 (Phase 13 closing tasks)

---

## Phase 7: User Story 5 — Draw a tool as a patch (P2)

**Goal**: the Patch editor builds tool patches that run in the Level 1 runtime.

**Independent test**: quickstart.md step 3.

### Tests for US5

- [X] T068 [P] [US5] Smoke case `ScriptingTests.RunToolPatch()`: the "Alternate mute" patch (On bar start → If bar odd → set_track_mute) compiles, runs over 8 bars and mutes track 1 on odd bars; an incompatible wire is refused with a reason; Show as script returns JavaScript that does the same (US5-2, FR-020)

### Implementation for US5

- [X] T069 [US5] Patch document model and JSON round-trip (format "nota.patch", `formatVersion` 1, blocks, wires, layout; unknown keys kept) in `src/managed/Nota.Scripting/Patches/PatchDocument.cs` (contracts/patch-format.md)
- [X] T070 [US5] Tool-patch block catalogue (`event.*`, `op.<catalogue name>` generated from `ToolCatalog` schemas, `user.<slug>`, `logic.*`, `value.*`, `list.*`) with port types `event` and `value`, in `src/managed/Nota.Scripting/Patches/ToolBlocks.cs`
- [X] T071 [US5] `ToolPatchCompiler` in `src/managed/Nota.Scripting/Patches/ToolPatchCompiler.cs`: type checks, lowering to the script IR run by `ScriptHost`, and printing that IR as read-only JavaScript (FR-020, research R12)
- [X] T072 [US5] `PatchEditor` control (hosted in a window for tool patches, and in the device editor window from step 7) in `src/managed/Nota.App/Scripting/PatchEditor.cs`: header (name and origin; Show as script; Listening state), block browser with search and group counts, dotted board — mockup.html § 3
- [X] T073 [US5] Board interactions in `src/managed/Nota.App/Scripting/PatchBoard.cs` (+ `.Wires.cs`, `.Boxes.cs`): drag from the browser, move boxes, wire from port to port with live type checking and a refusal tooltip, delete, select (orange outline), dashed event wires and solid value wires, port shapes (square event, diamond value, round audio, diamond control in Steel — device port kinds are drawn from step 7) — every edit undoable (FR-019)
- [X] T074 [US5] Box rendering in `src/managed/Nota.App/Scripting/PatchBox.cs`: raised like a Modular node (corner 7, `Shadow.Card`), header 22 tinted by family (event orange wash 16 %, operation Steel 24 %, logic `DeviceHeader`, audio `Success` 22 %, control T6 24 %), 18-px rows with inline values, error highlight on a failing box (US5-3)
- [X] T075 [US5] Enable `draft_tool_patch` in `ScriptTools` and open tool patches from the Scripts list (Script | Patch toggle)
- [X] T076 [US5] PR gates for delivery step 3 (Phase 13 closing tasks)

---

## Phase 8: Custom devices, DSP script, audio effects — US10 + US7 (P3, delivery step 4)

**Goal**: a Custom audio effect on a track with its card and editor window (Code + Assistant), written as a DSP script compiled on the managed side, verified and run by `modules/customdevice`.

**Independent test**: quickstart.md steps 4–7, rows 1–9.

### Tests for step 4

- [X] T077 [P] [US10] Smoke case `DspScriptTests.RunChecker()` in `tests/Nota.SmokeTest/DspScriptTests.cs`: every refusal of contracts/dsp-script.md § Refused gives its message, line and column; the Soft drive and tremolo scripts pass; a `percent` parameter reads 0–1 (FR-035, FR-036)
- [X] T078 [P] [US10] Smoke case `DspScriptTests.RunGolden()`: fixtures in `tests/Nota.SmokeTest/Fixtures/custom/` compile to their golden program bytes, and `nota_engine_custom_program_load` accepts every golden and refuses every corrupted variant with the matching error code (contracts/device-program.md)
- [X] T079 [P] [US7] Native self-tests in `src/native/nota.engine/modules/customdevice/src/CustomDeviceSelfTests.cpp` (run from the engine's `SelfTests`): verifier refusals (unknown opcode, backward jump, register out of range, `loop` over 256, cost over 4,096 per sample, intrinsic arity or state mismatch, over 1 MiB); interpreter rules (division by zero 0, index wrap, `sel`, `fma`); the backstop counter trips on a hand-made over-cost program
- [X] T080 [P] [US7] Smoke case `CustomDeviceTests.RunTremolo()` in `tests/Nota.SmokeTest/CustomDeviceTests.cs`: the tremolo script against a reference render within −90 dBFS; Depth automation followed; offline export equals real time (US7-1, US7-4, FR-027)
- [X] T081 [P] [US7] Smoke case `CustomDeviceTests.RunNonFinite()`: `return [1 / 0, 0]` → that block silent, fault 1, other tracks unchanged; `clear_fault` resumes (FR-026)
- [X] T082 [P] [US7] Smoke case `CustomDeviceTests.RunDropoutBlame()`: a test-only intrinsic that spins past the period → one xrun, fault 2 from the next block, overrun reported; no bypass in offline render (FR-026, edge case)
- [X] T083 [P] [US10] Smoke case `CustomDeviceTests.RunApplyUndo()`: apply a new script while playing → heard within 1 s, the step at the swap below −90 dBFS, parameter values with unchanged ids kept; Undo restores the previous source and program; a compile error keeps the last version (US10-3, US10-4, FR-023, SC-010)
- [X] T084 [P] [US7] Fuzz case `DspScriptTests.RunFuzz()`: 10,000 generated scripts through check, compile and load, and 10,000 random or mutated byte strings into the verifier → no crash, no hang, no program over its bound accepted (SC-014)
- [X] T085 [P] [US7] Perf cases in `tests/perf/nota_perf.cpp`: the Soft drive and tremolo programs vs comparable built-in effects, ratio ≤ 3.0 (SC-012)

### Engine for step 4

- [X] T086 [US7] Create the module `src/native/nota.engine/modules/customdevice/` (CMake target depending on `dsp` only, public `include/nota/customdevice/CustomDeviceApi.h` under 180 lines, private `src/`), and add it to the module DAG in `ARCHITECTURE.md`
- [X] T087 [US7] Program format and verifier in `modules/customdevice/src/program/` (`Format.{h,cpp}`, `Verifier.{h,cpp}`, `Program.{h,cpp}`): read the sections of contracts/device-program.md, refuse per § Verifier, compute each entry's static cost, allocate frame, state and buffers for one instance at the current sample rate (research R13, R22)
- [X] T088 [US7] Interpreter in `modules/customdevice/src/vm/` (`Interpreter.{h,cpp}`, `Frame.h`): `f64` registers, a dispatch table (computed goto where available), fused instructions, the block-rate section run once per block, the per-call backstop counter; no allocation, locks, I/O or exceptions (AR-6, research R22)
- [X] T089 [US7] `IntrinsicRegistry` in `modules/customdevice/src/intrinsics/IntrinsicRegistry.{h,cpp}` (a registry, no `switch` factory) and the step-4 families, one file each, wrapping `dsp/primitives`: math and conversions, smoothing, filters (`lowpass`, `highpass`, `bandpass`, `svf`, `ladder`, `biquad`, `allpass`), oscillators, `noise`, delay over `buffer`, `envelopeFollower`, `lfo`, sample-and-hold, transport, scope and meter taps (research R16)
- [X] T090 [US7] `CustomAudioEffect` host in `modules/customdevice/src/devices/CustomAudioEffect{Params,Dsp,Device}.{h,cpp}`: current/next program swap through the command queue with a 10 ms cross-fade, parameters by slot with carry-over by id, `ScopedNoDenormals`, the strided non-finite check, the over-run fault with code offset, `latencySamples()` from the program, taps into SPSC rings, retire through the existing queue (research R13, R14)
- [X] T091 [US7] Dropout blame in the engine render path (`modules/engine/src/core/` where xruns are counted): custom device hosts force `DeviceTelemetry` on; on an xrun the custom device whose time in that block ≥ the overrun (on its own render thread under `AudioThreadPool`), the largest if several, gets fault 2 and bypasses from the next block; skipped in offline render (research R14)
- [X] T092 [US7] Append `AudioEffectKind::Custom` in `modules/devices/include/nota/devices/DeviceIds.h`, register it in `modules/devices/src/Registration.cpp` (allowed in rack chains), and follow the `nota-instrument` kind checklist on the C# side
- [X] T093 [US7] C ABI in `modules/c_abi`: `nota_engine_custom_intrinsics_json`, `_program_load`, `_program_free`, `_set`, `_fault`, `_clear_fault`, `_set_trusted`, `_tap_read` (contracts/c-abi.md); P/Invoke and `IAudioEngine` wrappers in `src/managed/Nota.Infrastructure` and `Nota.Application`

### Compiler and app for step 4

- [X] T094 [US10] `DspChecker` in `src/managed/Nota.Scripting/Dsp/DspChecker.cs`: parse with Acornima, walk the AST, refuse everything outside the subset with the messages of contracts/dsp-script.md
- [X] T095 [US10] `Intrinsics`, `DspBinder` and `DspTypes` in `src/managed/Nota.Scripting/Dsp/`: read the catalogue from `nota_engine_custom_intrinsics_json`, resolve names, device and voice state, buffers and tables, parameters and their helpers, entry points per kind, call-site state for stateful intrinsics
- [X] T096 [US10] `DspLowering` and `ProgramEmitter` in `src/managed/Nota.Scripting/Dsp/`: inline functions, prove and unroll loop bounds, fold constants, hoist parameter-only maths to the block section, allocate registers, fuse common shapes, write the sections and the LINE map (contracts/device-program.md)
- [X] T097 [US10] `CustomDeviceService` in `src/managed/Nota.Scripting/Devices/CustomDeviceService.cs`: sources, parameter slots, applied and unapplied drafts, trust by fingerprint (`TrustStore`), compile on a worker thread, `program_load` + `custom_set`, rebuild on sample-rate change, `NoProgram` when the source is missing or no longer compiles
- [X] T098 [US10] Persist custom devices: sources as `custom/<id>.js` in the bundle referenced from `DeviceDto.State`, the library under `scripting/devices/`, in `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs` and `BundleContent.cs` (research R13, data-model.md)
- [X] T099 [US10] `CustomDeviceCard` in `src/managed/Nota.App/CustomDevices/CustomDeviceCard.cs`: 700 × 260 through `BuildCardShell` (name · preset menu · "Custom · audio effect" tag with an **Edit** button · power), the card layout from the script's `card` or 24-px knob rows, scope and meter views from `tap_read`, the fault row ("Turned off: it made the engine miss a block at 2:14.3 (7.8 ms over). Other devices kept playing." · Edit · Turn on; non-finite and stopped-at-line variants), the bypassed look when untrusted or with no program (FR-025, research R17) — run `nota-design`
- [X] T100 [US10] `DeviceEditorWindow` in `src/managed/Nota.App/CustomDevices/DeviceEditorWindow.cs` (+ `.Code.cs`): one per device, opened from Edit, the device menu and the palette, brought to front if open; header (track · device, kind tag, Apply, CPU chip, fault state); the Code view (Patch segment arrives in step 7); the Assistant pane (a second `AssistantView` over the same conversations, shown or hidden per window); Ctrl+S applies; unapplied text kept as a draft; follows the device and closes on delete or project close (FR-034, research R20)
- [X] T101 [US10] DSP completion and diagnostics in `src/managed/Nota.App/Scripting/CodeEditor.cs`: a completion source for intrinsics, parameters, entry points and event fields; error marks from `DspChecker` as the user types (debounced); device and voice state listed in the margin
- [X] T102 [US10] One undo step per apply, "Edit custom device", holding the previous and the new source, through the device-state gesture path in `src/managed/Nota.App/CustomDevices/CustomDeviceUndo.cs` (US10-4)
- [X] T103 [US10] Starter script (pass-through with Gain) and the browser and palette entry **Custom audio effect** in `src/managed/Nota.App/` browser providers and `src/managed/Nota.Presentation/PaletteProviders.cs` (US10-1)
- [X] T104 [US7] Assistant for devices: `list_dsp_library`, `read_custom_device`, `check_dsp` (Read) and `draft_custom_device` (Change) in `src/managed/Nota.Mcp/Tools/ScriptTools.cs`; `AssistantFocus` follows the focused editor window; a draft shows in that window with the diff bar and stays silent until Allow (FR-021a, US7-7, contracts/user-tools-mcp.md)
- [X] T105 [US10] Custom device trust: `set_trusted` from `TrustStore` on load and Allow; the trust bar counts custom devices (FR-014)
- [X] T106 `clang-format -i` on every new or changed file under `src/native/nota.engine/` and `tests/perf/`; `test_headers_compile`, `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`; then PR gates for delivery step 4 (Phase 13 closing tasks)

**Step 4 as built** (2026-12-10). Deviations: the smoke cases live in
`CustomDeviceTests.cs` (no `DspScriptTests.cs`); the compiler is `DspCompiler.cs` +
`DspCompiler.Code.cs` + `DspChecker.cs` rather than separate binder/lowering/emitter files;
the program swap goes through a mailbox in the device host, not the engine command queue;
compiling runs on the calling thread; dropout blame (T091) uses the host's own block timing
rather than the engine's xrun counter; the card is `CustomDeviceBody` with one knob per
parameter (no `card` layout from the script); undo is the engine's device-state step
(`recordStateStep`), with no separate `CustomDeviceUndo.cs`.

Closed 2026-12-11: the interpreter runs a straight `process` 32 samples at a time
(`ChunkInterpreter.cpp`) instead of computed goto and block-rate hoisting (T088); the
tremolo is ≈2.6× Nota Orbit, guarded at 3× by `--custom-cost` in the smoke test rather
than `nota_perf` (T085, SC-012). Golden programs for five fixtures (T078). The tremolo
matches a computed reference at −133 dBFS, Depth follows automation, live equals offline
(T080). The dropout blame is checked by the native self-test, because the C ABI does not
offer the test-only slow intrinsic (T082). A swap is checked sample by sample against the
10 ms cross-fade (T083). The fuzz runs 10,000 scripts and 10,000 program byte strings (T084).
Applied scripts are kept in `scripting/devices/<fingerprint>.js` and found again when a
project lacks one (T098). The editor completes the library, parameters and entry points
(T101); the Assistant's focus follows the editor in front (T104); the Scripts panel's trust
bar counts custom devices and Allow all allows them (T105). The custom device's right-click
menu has **Edit script**. The editor's CPU chip reads `nota_engine_custom_load` (the share
of each live block, smoothed), and **Edit custom device script** in the palette opens the
focused custom device or the selected track's first (T100). Gates (T106): clang-format on
the changed native files, `test_headers_compile` builds, the module's self-tests and
`scripts/build-win.ps1` pass; the strict MSVC preset fails across the whole engine on C4251
as before this work, so the strict clang build and `dev-asan` are left to CI.

---

## Phase 9: User Story 6 — Build a MIDI effect (P3, delivery step 5)

**Goal**: the Custom MIDI effect, written as a DSP script with event entry points and `send()`, sample-accurate.

**Independent test**: quickstart.md steps 4–7, rows 10–11.

- [X] T107 [P] [US6] Smoke case `CustomDeviceTests.RunMidiFifth()` (in `CustomMidiDeviceTests.Running`): the fifth-echo script at 120 BPM offline → the second note starts exactly 0.125 s × sr samples later at half velocity (SC-008)
- [X] T108 [P] [US6] Smoke case `CustomDeviceTests.RunMidiSwap()` (in `CustomMidiDeviceTests.Swap`, with undo): apply while a note is held → a note-off for the old program's notes; the new version within 1 s; parameters carried over (US6-2, FR-023)
- [X] T109 [P] [US6] Smoke case `DspScriptTests.RunEventRecords()` (in `CustomMidiDeviceTests.Compiler`): spread copies of event records compile; an object literal that is not one is refused; `send` outside a MIDI device is refused
- [X] T110 [US6] Event entry points (`onNote`, `onNoteOff`, `onTick`; `onCC` refused, T155), event records, `send`, `noteOn`/`noteOff` and `beats()` in `Nota.Scripting/Dsp/DspCompiler.Events.cs`
- [X] T111 [US6] Event support in the interpreter: `ldev`/`stev`/`send`, a preallocated output event buffer per block (overflow counted; the count is not on the card yet, it needs a C ABI read), sample positions within the block, in `modules/customdevice/src/vm/`
- [X] T112 [P] [US6] MIDI and transport intrinsics in `modules/customdevice/src/intrinsics/Midi.cpp`: `noteValue` at the current tempo, scale and chord helpers, seeded `random`, counters
- [X] T113 [US6] `CustomMidiEffect` host in `modules/customdevice/src/devices/CustomMidiEffect{,Dsp}.cpp` on a `CustomDeviceCore` shared with the audio effect: held-note tracking, note-offs for the old program's notes on swap
- [X] T114 [US6] Append `MidiEffectKind::Custom`, register it, follow the C# kind checklist; starter script and the browser and palette entry **Custom MIDI effect**
- [X] T115 `clang-format -i` and the native gates, then PR gates for delivery step 5 (Phase 13 closing tasks)
- [ ] T155 [US6] Controllers in MIDI effects: carry CC and expression through the engine's MIDI-effect chain, then `onCC(c)` with `number`, `value`, `channel`, `at` (refused until then)

---

## Phase 10: User Story 8 — Build an instrument (P3, delivery step 6)

**Goal**: the Custom instrument: the user writes one voice; Nota runs voices, stealing and MPE.

**Independent test**: quickstart.md steps 4–7, row 12.

- [X] T116 [P] [US8] Smoke case `CustomDeviceTests.RunInstrumentVoices()` (as built: `CustomInstrumentTests`, part of `--custom-devices`): 8 voices, an 8-note chord, then a 9th note steals as the built-ins do; MPE pitch moves only its note; a loaded sample is saved with the project (US8-1, US8-2, US8-3)
- [X] T117 [P] [US8] Perf case in `tests/perf/nota_perf.cpp`: the two-saw instrument, 16 voices at 48 kHz, inside the block budget with margin (SC-013)
- [X] T118 [US8] Voice entry points, voice state and the `note` record in the compiler (`DspBinder`, `DspLowering`, `ProgramEmitter`)
- [X] T119 [P] [US8] Voice intrinsics in `modules/customdevice/src/intrinsics/Voice.cpp`: `adsr`, sample playback over a buffer, note fields with MPE bend, pressure and slide
- [X] T120 [US8] `CustomInstrument` host in `modules/customdevice/src/devices/CustomInstrument{Params,Dsp,Device}.{h,cpp}` over `dsp/poly/PolyVoiceManager` (as built: `CustomInstrument.{h,cpp}` + `CustomInstrumentDsp.cpp` with PolyVoiceManager's stealing rule in its own voice table, since each voice owns its call-site state in the program's memory): voice frames preallocated for `voices` "1–64", the engine's stealing rule, a release fade of old voices on swap (FR-028)
- [X] T121 [US8] Sample buffers: `nota_engine_custom_buffer_set`, loading off the audio thread from the card or editor, saved in the bundle beside the source (as built: `custom/samples/<fingerprint>.wav`, the fingerprint in the instrument's state; `nota_engine_custom_buffer_fingerprint` says which to load again after undo or opening)
- [X] T122 [US8] Append `InstrumentKind::Custom`, register it, follow the C# kind checklist; Voices in the editor window header; starter script and the browser entry **Custom instrument**
- [X] T123 `clang-format -i` and the native gates, then PR gates for delivery step 6 (Phase 13 closing tasks)

---

## Phase 11: Device patches — the Patch view and formula boxes (P3, delivery step 7)

**Goal**: every custom device kind can be drawn as a patch in the editor window's Patch view, compiling to the same program; formula boxes; Code and Patch stay in step (FR-029, FR-037, FR-039).

**Independent test**: quickstart.md steps 4–7, rows 13–14.

- [X] T124 [P] [US7] Smoke case `DspScriptTests.RunPatchParity()`: the tremolo patch with a formula box and the tremolo script render equal within −120 dBFS; a code-written device opens in Patch as one `script` box; Convert to code makes the code the source (SC-012, FR-039)
- [X] T125 [P] [US7] Smoke case `DspScriptTests.RunPatchErrors()`: unknown block, type mismatch, an input with two wires, a cycle without `delay`, over the limits → errors naming the block or wire; a formula typo gives its line and column
- [ ] T126 [P] [US7] Perf case in `tests/perf/nota_perf.cpp`: a 50-block audio patch vs a comparable built-in, ratio ≤ 2.0 (SC-009) — the case is in (`phaser-12` vs `custom-patch-50`, patches in `perf/`), the ratio is not met: the 50-box phaser patch costs about 13x Nota Phaser at 12 stages (it does several times the work), the 20-box equivalent of the Phaser about 3x; open until the interpreter is faster
- [X] T127 [US7] Device kinds in `src/managed/Nota.Scripting/Patches/PatchDocument.cs` and `DevicePatchCompiler.cs`: type checks, cycles through `delay`, lowering to the DSP IR of `DspLowering` (contracts/patch-format.md, research R12)
- [X] T128 [US7] The device block catalogue from the intrinsic catalogue plus `in`, `out`, `param.out`, `value.*`, `formula` and `script`, and `list_patch_blocks` / `check_dsp` with patches, in `src/managed/Nota.Scripting/Patches/DeviceBlocks.cs`
- [X] T129 [US7] Formula boxes: DSP snippets over inlets, outlets and box state, compiled on confirm, keeping the last good version, in `DspBinder` and `src/managed/Nota.App/Scripting/PatchBox.Formula.cs` (Geist Mono in a groove, the error line under it) — mockup.html § 4
- [X] T130 [US10] The Patch view in `src/managed/Nota.App/CustomDevices/DeviceEditorWindow.Patch.cs`: the `PatchEditor` control with device port kinds, the `script` box for code-written devices, the read-only code from `DspPrinter` for patch-built devices, **Convert to code**; apply as one undo step (US10-6, FR-039)
- [X] T131 [US7] Card layout mode in the Patch view (place controls, bind to parameters, sections) in `src/managed/Nota.App/CustomDevices/CardDesigner.cs` (palette, stage, `CardInspector`), drawn with `CardControls` on the device card from `Nota.Application.Patches.FreeCard` (`card.controls`, contracts/patch-format.md § Card); a script's `card: { sections }` still lays out knobs (redesign: mockups/device-editor.html)
- [X] T132 [US7] `draft_custom_device` with a patch; the draft diff for patches (added, removed and changed boxes outlined)
- [ ] T133 PR gates for delivery step 7 (Phase 13 closing tasks)

---

## Phase 12: User Story 9 — Keep and share (P3, delivery step 8)

**Goal**: library browsing, embedding, export and import of every item kind.

**Independent test**: quickstart.md step 8.

- [X] T134 [P] [US9] Smoke case `ScriptingTests.RunShare()`: export a custom device and a user tool, import them with an empty `NOTA_DATA_DIR` → `Untrusted` until Allow, then they behave the same; a project that embeds them opens with no library copy (SC-011, US9-3)
- [X] T135 [US9] Export and import of single files (`.notatool`, `.notadevice`: item, metadata name/author/version/description, source) in `src/managed/Nota.Scripting/Library/ScriptExchange.cs`; Import…/Export… in the Scripts panel (tools), Export… in a custom device's card menu and on a Patch row, Import device… on a Patch row and in the palette (FR-032)
- [X] T136 [US9] Embed every used tool, patch and device on save; on open, use the embedded copy when the library copy differs and offer "Update library" / "Update project" (never silently): a project tool's menu in the Scripts panel, and a device card's Save / **Use the saved version** (`ScriptingService.Exchange.cs`, `CustomDeviceService.Library.cs`; FR-031, US9-2)
- [X] T137 [US9] Saved custom devices (Session 2026-12-16): `DeviceLibrary` in `src/managed/Nota.Scripting/Library/DeviceLibrary.cs` keeps `scripting/devices/library/<id>.notadevice` ([contracts/device-file.md](contracts/device-file.md)); **Save** and **Save as…** in their own section of a custom device card's right-click menu (Save as asks for a name and renames the source); the browser lists them in a **Patch** section after Built-in and Plug-ins on the tab of their kind, added to a track by double-click or drag like any device (US10-5, FR-030)
- [ ] T138 [US9] PR gates for delivery step 8 (Phase 13 closing tasks below)

---

## Phase 12b: Experimental feature flag (FR-040)

**Goal**: everything of this feature is offered only with **Settings › Experimental ›
Scripting** on (off by default; read at start).

- [X] T151 `FeatureFlags` in `src/managed/Nota.Application/Features/FeatureFlags.cs` (the flags, their titles and descriptions; the values fixed for the run from `Settings.ExperimentalFeatures`) and the **Experimental** page in `src/managed/Nota.App/PreferencesWindow.Experimental.cs`
- [X] T152 Gate the app: the Scripts panel, its key, View menu and overflow items, `view.scripts` and `device.editScript`, user tools in the palette and Shortcuts, listeners and user tools in `ScriptingService`, Custom devices in the browser, Edit on the card and in its menu
- [X] T153 Gate the MCP server and the Assistant's catalogue: `[FeatureGate]` on `ScriptTools` and `CustomDeviceTools`
- [X] T154 Smoke case `FeatureFlagTests`: off by default; with the flag off the gated MCP operations, browser entry and user tools are absent, a project with a custom device still opens and plays; with it on they are back

## Phase 13: Polish & cross-cutting concerns

- [ ] T139 [P] User docs (EN + RU) for Scripts, user tools, listeners, tool patches, custom devices, the DSP script and the device editor window via the `nota-docs` skill
- [ ] T140 [P] FEATURES.md entries for each step via the `nota-features` skill
- [ ] T141 Redraw mockup.html: the Scripts panel in the right-hand area with the Assistant below it (FR-005a) and the device editor window with Code, Patch and Assistant panes (FR-034) — before step 4's UI work
- [ ] T142 Run every row of quickstart.md and record the results in the step's pull request
- [ ] T143 Run `/speckit-converge` and reach **Converged** before the last step's pull request

### Nota closing tasks (per delivery step — the PR gates)

- [ ] T144 Run `scripts/build-win.ps1` (or `scripts/build.sh` / `scripts/build-linux.sh`) until native + managed + smoke test are green
- [ ] T145 AGPL-3.0-only SPDX two-line header on every new source file
- [ ] T146 New dependency: Jint, Acornima and AvaloniaEdit checked and listed in `LICENSES/third-party.md` in step 1 (done); none in later steps → N/A
- [ ] T147 `CHANGELOG.md` `[Unreleased]` entry for each step
- [ ] T148 FEATURES.md (`nota-features`), docs (`nota-docs`) and shortcuts (`nota-shortcuts`, step 1) updated
- [ ] T149 Engine behaviour changes (undo cancel, history suspend, custom devices) covered by `tests/Nota.SmokeTest`
- [ ] T150 `clang-format -i` on every modified C/C++ file; `test_headers_compile`, strict warnings, `dev-asan` and clean `clangd` pass

---

## Dependencies & execution order

### Phases

- **Setup (1)** → **Foundational (2)** → US1 (3) → US2 (4) → US4 (5) → Phase 5b: delivery step 1, one pull request.
- **US3 (6)** needs step 1.
- **US5 (7)** needs step 1. It is independent of US3, but its event boxes use US3's `EventHub` to run, so do US3 first or stub events.
- **Step 4 (8)** needs step 1 only (Scripts panel, `CodeEditor`, `TrustStore`, `AssistantFocus`); the mockup redraw comes before its UI tasks.
- **Step 5 (9)** and **step 6 (10)** each need step 4 and are independent of each other.
- **Step 7 (11)** needs the `PatchEditor` control from US5 and step 4; the patch kinds for MIDI and instruments need steps 5 and 6.
- **US9 (12)**: export and import of scripts can come right after step 1; device parts need step 4.
- **Polish (13)** runs with each step.

### Within a phase

Tests first (they fail), then engine, compiler, service, UI, then the PR gates.

### Parallel opportunities

- Step 1 remainder: T055 beside T051–T054; T037–T039 beside Phase 5b.
- Step 4: the engine tasks (module, verifier, interpreter, intrinsics, host) and the managed compiler tasks (checker, binder, lowering, emitter) run in parallel once the program format (contracts/device-program.md) is fixed; the golden fixtures join them. Tests of step 4 together.
- Steps 5 and 6 in parallel in separate worktrees after step 4 (they touch different hosts and intrinsic files; coordinate on `DspBinder.cs`).
- Delivery steps 2 (US3) and 3 (US5) can go in parallel after step 1 (coordinate on `ScriptHost.cs`).

## Parallel example: step 4

```text
Task: "Program format and verifier in modules/customdevice/src/program/"
Task: "DspChecker in src/managed/Nota.Scripting/Dsp/DspChecker.cs"
Task: "Smoke case DspScriptTests.RunChecker()"
Task: "Native self-tests in CustomDeviceSelfTests.cpp"
```

## Implementation strategy

### MVP first

Setup → Foundational → US1 → US2 → US4 → Phase 5b = delivery step 1: scripts, user tools in
every entry point, drafts and trust, Scripts beside the Assistant. This alone delivers
"MCP, but with my own tools".

### Incremental delivery

Step 2 (listeners) → step 3 (tool patches) → step 4 (custom devices, DSP script, audio
effects) → steps 5 and 6 (MIDI effects, instruments) → step 7 (device patches) → step 8
(sharing). Each is one pull request that leaves the app shippable. Step 4 is the largest
and the riskiest (interpreter speed, SC-012): measure the perf cases before its UI work.

## Notes

- [P] = different files and no dependency on an unfinished task.
- Commit after each task or logical group; on `develop` by default, or a branch per step for a pull request (CLAUDE.md).
- Engine final gates apply to every task that edits `src/native/nota.engine/` or `tests/perf/`.
