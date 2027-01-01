<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Tasks for track templates · #1290

Use the [spec](spec.md), [plan](plan.md), [research](research.md), [data model](data-model.md), [contracts](contracts/track-templates.md) and [quickstart](quickstart.md). Paths start at the repository root. New filenames are proposed. P marks work that can run concurrently after its prerequisites. Check off a task only after verifying its outcome.

## Phase 1 — Setup

- [x] T001 Confirm ownership of #1290 per CONTRIBUTING.md and record the Windows build and desktop architecture baseline in specs/164-track-templates/quickstart.md before edits.
- [x] T002 [P] Map deepCloneTrack in src/native/nota.engine/modules/engine/src/tracks/TrackLifecycle.cpp to TrackDto in src/managed/Nota.Infrastructure/Persistence/ProjectModel.cs. Record missing setup, device, link and content fields in specs/164-track-templates/data-model.md.

## Phase 2 — Blocking foundations

- [X] T003 [P] Add a failed-insertion smoke fixture in tests/Nota.SmokeTest/TrackInsertionTests.cs and register in tests/Nota.SmokeTest/Program.cs. Start with a populated redo stack, inject failure after one track and check unchanged graph, history, clipboard and selection. Check successful publication count and undo.
- [x] T004 [P] Define list, save, insert, placement, revision, warnings and failure contracts in src/managed/Nota.Application/Ports/ITrackTemplateStore.cs per contracts/track-templates.md. Keep engine handles and persistence DTOs private to adapters.
- [x] T005 [P] Add project round-trip regression coverage in tests/Nota.SmokeTest/TrackPersistenceTests.cs and extract reusable per-track capture and restore helpers from src/managed/Nota.Infrastructure/Persistence/ProjectService.cs. Preserve full project reset and migration semantics for project open only.
- [x] T006 After T003, factor candidate creation and placement from src/native/nota.engine/modules/engine/src/tracks/TrackLifecycle.cpp into TrackInsertion.cpp. Stage fresh tracks only, guard against nesting and keep existing tracks read-only.
- [X] T007 Isolate staged setters, sample ownership, plug-in lifecycle and history in src/native/nota.engine/modules/engine/src/tracks/TrackInsertion.cpp and src/native/nota.engine/modules/engine/src/core/EngineHistory.cpp. Abort without publishing or clearing redo. Validate graph order and latency before one undoable commit.
- [x] T008 Declare scoped begin, commit and abort in src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h and implement in src/native/nota.engine/modules/engine/src/api/TrackAndClipApi.cpp with opaque handles, integer errors and exception containment.
- [x] T009 Bind in src/managed/Nota.Engine/Interop/ and expose scoped insertion in src/managed/Nota.Engine/TrackCollection.Editing.cs. Abort unfinished scopes on disposal. Run T003 including late device failure and ordinary Paste regression before proceeding.

**Checkpoint** No intermediate audible graph or extra history entry. Complete T001–T009 before story work.

## Phase 3 — US1 · Start another song with the same band (P1, MVP)

**Goal** Save and insert independent single or multi-track setups across projects.
**Independent test** Restart with only a guide track, insert five tracks in order and compare with Duplicate. Run SC-001, SC-002, SC-004 and SC-007 including the solo vocal case.

- [X] T010 [P] [US1] Add save defaults, cancellation, stale revision, invalid entry and placement cases to tests/Nota.UnitTests/TrackTemplateTests.cs. Assert selection and named entries survive failed operations.
- [x] T011 [P] [US1] Add the four media combinations, plug-in state, nested samples, takes, Session slots, automation, missing files and destination reopen tests to tests/Nota.SmokeTest/TrackTemplateTests.cs. Register the fixture in tests/Nota.SmokeTest/Program.cs.
- [X] T012 [US1] Implement versioned revision, track keys, route descriptors and asset manifests in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateDocument.cs. “Reject unknown future versions.” Migrate supported payloads and validate references, counts and bounds before use.
- [x] T013 [P] [US1] Capture eligible tracks in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateCapture.cs using T005 and T002. “Flatten selected roots in project order, retaining nested descendants once.” Exclude master and returns. “Detach roots from omitted parents.” Preserve all setup including samples, presets and manual edits. “Exclude arrangement clips, takes, Session content and automation when content is off.”
- [X] T014 [P] [US1] Implement asset traversal and hashing in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateMedia.cs using BundleContent and ClipFiles.Source. Include only retained media, use “either a confined relative asset key or an absolute reference” and always embed device state. Stream copies off-thread with stable sources. Materialise in-memory audio or explain why reference mode needs copying.
- [X] T015 [P] [US1] Implement root catalogue and staged replacement in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateLibrary.cs under NotaPaths with NOTA_DATA_DIR support. “Use generated IDs for storage paths.” “Confirm replacement against the revision shown to the user.” Publish verified entries atomically, protect active readers and clean failed staging.
- [X] T016 [US1] Implement strict additive restore in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateRestore.cs. “Validate all use sites and file readability before insertion.” Check dependencies and capacity. Acquire destination-owned media, create fresh tracks, hydrate devices and included content and reject silent device loss. “Keep Session slots by scene position without replacing destination scene settings.” Retain assets through redo and project save. “On abort release only assets acquired by this attempt.”
- [X] T017 [US1] Connect save and insert in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TrackTemplateStore.cs and src/managed/Nota.Application/TrackTemplates/TemplateWorkflow.cs. Recheck project, revision and anchor after worker I/O. Commit synchronously on the control thread. Reject unsupported route graphs explicitly until US2.
- [x] T018 [P] [US1] Implement save state and validation in src/managed/Nota.Presentation/ViewModels/TrackTemplateViewModel.cs and a themed dialog in src/managed/Nota.App/TrackTemplateDialog.cs. Reset Include track content off and Copy media into template on at each opening. Confirm overwrite and support cancellation.
- [x] T019 [P] [US1] Add localized commands in src/managed/Nota.Application/Localization/en.json and src/managed/Nota.App/ArrangementView.TrackTemplates.cs. Wire Save as Track Template, selected Add track → From template and empty Add track from template via ArrangementView.cs. Follow PlaceNewTrack for clicked rows and append at root for empty space.
- [x] T020 [P] [US1] Add Track Templates to src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs and src/managed/Nota.App/BrowserView.TrackTemplates.cs. Drag entry ID and revision to the indicated insertion point. Reject stale drops.
- [x] T021 [US1] Compose focused services in src/managed/Nota.App/App.axaml.cs and bind menus, save dialog, drop handlers, warnings and catalogue refresh in src/managed/Nota.App/MainWindow.TrackTemplates.cs. Run T010–T011 and verify all three entry points.

## Phase 4 — US2 · Reuse a routed group independently (P2)

**Goal** Preserve internal relationships and reconnect external routes safely.
**Independent test** Insert the same group twice, adjust one bus and undo and redo an insertion. Verify SC-003 and SC-005 with zero, one and two matching returns.

- [x] T022 [P] [US2] Exercise missing, ambiguous, wrong-type and unique matches, master fallback and cycle rejection in tests/Nota.UnitTests/TemplateRoutingTests.cs.
- [X] T023 [P] [US2] Test nested groups with selected descendants, duplicate copies, reordered return slots, automation, MIDI and sidechains through playback and reopen in tests/Nota.SmokeTest/TemplateRoutingTests.cs. Register in tests/Nota.SmokeTest/Program.cs.
- [x] T024 [US2] Encode internal keys, master, hardware and external name/type descriptors for inputs, outputs, sends, MIDI, device and modulation links in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateCapture.cs. Preserve levels and filters.
- [x] T025 [P] [US2] Implement src/managed/Nota.Application/TrackTemplates/TemplateRouteResolver.cs against pre-insertion tracks only. Require one exact name and type match. Unresolved outputs use master, unresolved sends and inputs disconnect. “Map return sends and their automation together.” Omit unresolved send automation and report each fallback.
- [X] T026 [US2] Integrate a second restore pass in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateRestore.cs. “Map every local track, clip, link group and device reference to fresh identities per insertion.” Restore group order and relationships, validate cycles and replace T017’s temporary restriction. Run T022–T023 and confirm consolidated warnings.

## Phase 5 — US3 · Organise reusable setups (P2)

**Goal** Mirror nested folders across the library and both menus.
**Independent test** Save Guitars/Electric/Rhythm and Guitars/Acoustic/Rhythm. Restart and test all six paths per SC-006. Replace only the electric setup.

- [x] T027 [P] [US3] Add folder isolation, path escape, invalid names, stale overwrite and restart cases in tests/Nota.UnitTests/TemplateLibraryTests.cs.
- [X] T028 [P] [US3] Add tree parity, empty library, keyboard navigation and saved selection cases in tests/Nota.UnitTests/TemplateCatalogueTests.cs.
- [x] T029 [US3] Implement parent IDs and sibling validation in src/managed/Nota.Application/TrackTemplates/TemplateNames.cs and persist in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/TemplateLibrary.cs. “Proposed name policy trims whitespace and compares case-insensitively within one folder.” “Reject blank names, separators, traversal and cycles.”
- [x] T030 [US3] Add root and nested folder creation and selection in src/managed/Nota.App/TrackTemplateDialog.cs and src/managed/Nota.Presentation/ViewModels/TrackTemplateViewModel.cs. Localize new labels in src/managed/Nota.Application/Localization/en.json.
- [x] T031 [US3] Render one metadata tree through src/managed/Nota.App/BrowserView.TrackTemplates.cs and src/managed/Nota.App/ArrangementView.TrackTemplates.cs. Refresh both menus and Browser after changes. Verify T027–T028 and SC-006.

## Phase 6 — Integration and Nota closing gates

- [x] T032 [P] Verify AGPL headers per CONTRIBUTING.md and audit dependencies against LICENSES/third-party.md. Record N/A if unchanged, otherwise check licensing and add required rows.
- [x] T033 [P] Add an Unreleased entry to CHANGELOG.md, update FEATURES.md via nota-features and manual pages via nota-docs. Record nota-shortcuts as N/A unless bindings changed.
- [ ] T034 Confirm engine cases are registered in tests/Nota.SmokeTest/Program.cs. Run clang-format -i on every changed native source and header in src/native/nota.engine/ and any changed perf or benchmark files. Check strict presets, headers, JUCE exports, clangd and performance per ARCHITECTURE.md.
- [X] T035 Run scripts/build-win.ps1 through native, managed and smoke success. Execute the Release unit, architecture and engine boundary checks in specs/164-track-templates/quickstart.md. Address regressions without relaxing baselines.
- [ ] T036 Run all manual scenarios in specs/164-track-templates/quickstart.md across the four themes. Record observed results and check keyboard access, playback, rollback and saved projects.
- [ ] T037 Run speckit-converge against specs/164-track-templates/spec.md and tests until Converged. Verify every FR-001–FR-009 and SC-001–SC-007 and reference #1290 in the submission.

## Dependencies and execution order

Setup → foundations → US1 → (US2 and US3) → closing gates. US2 and US3 share the completed US1 contracts. Serialize shared registration edits and rerun the combined smoke suite. Within each phase follow ID order except for the independent examples below.

## Parallel examples

- Setup and foundations — T001 with T002, then T003/T004/T005. T006–T009 depend on T003.
- US1 — T010 with T011. After T012, T013/T014/T015 can proceed together. T018/T019/T020 use T004 contracts and join at T021.
- US2 — T022 with T023, then T024 with T025 before T026.
- US3 — T027 with T028 before T029. Closing checks T032 and T033 can overlap.

## Implementation strategy

First prove atomic insertion, then demonstrate US1 with a self-contained band and a root-level library. This is the internal MVP. Complete routing and folder support before release. Keep new actions unavailable for unsupported inputs until the relevant story passes. Run the full closing gates after integration.

## Phase 7: Convergence

- [X] T038 Validate every saved track reference and media or state use site before restoring in src/managed/Nota.Infrastructure/Persistence/TrackTemplates/ per FR-007 (partial)
- [X] T039 Verify send levels with different bus indices, same-name wrong-type candidates and fallback outputs in tests/Nota.SmokeTest/TrackTemplateTests.cs per FR-005 and SC-005 (partial)
- [X] T040 Limit save actions in src/managed/Nota.App/ArrangementView.cs to Duplicate-eligible headers per FR-001 (partial)
- [ ] T041 Verify UI across themes and native gates in specs/164-track-templates/quickstart.md per T034 and T036 (partial)

- [X] T042 Share the preset menu and implement revision-checked reveal and deletion for FR-010.
- [X] T043 Test menu parity, replacement safety, failed removal and catalogue refresh.

- [X] T044 Implement library and nested folder context menus with confirmed subtree deletion.
- [X] T045 Verify legacy folders, stale confirmations, recursive deletion and menu events.

## Phase 8: Convergence

- [ ] T046 **CRITICAL** Complete T034–T035 and T041 on the final tree. Record a green build-script run including full smoke, strict presets and ASan, standalone headers, JUCE exports, clangd and performance results in quickstart.md. Distinguish baseline failures without relaxing gates per Constitution IV and IX (partial)
- [X] T047 Inject a late restore failure after sample and device creation in TrackInsertionTests.cs. Verify resource cleanup, existing tracks, selection, clipboard, undo and redo, and zero failed versus one successful graph publication. Correct any leaked state in EngineHistory.cpp and TemplateRestore.cs per FR-007, T003, T006–T009 and T016
- [x] T048 Preserve External MIDI role assignments across capture and insertion. Resolve destination roles without changing existing project roles and handle absent roles explicitly. Test matching and missing roles in TrackTemplateTests.cs per FR-003 and FR-005
- [X] T049 Reject unsupported instrument kinds and invalid state before project-loader fallback. Check capacity and restored device identities and state, including nested devices, before commit. Test damaged payloads while preserving the confirmed missing-reference exception per FR-003, FR-007, SC-004, T012, T016 and T038
- [x] T050 Bind save selection to the originating project before opening the dialog and recheck it after worker I/O before catalogue publication. Test project changes with reused track IDs and stale replacements in TrackTemplateTests.cs per FR-002, FR-007, T010 and T017
- [x] T051 Compare saved setups with Duplicate, including a solo vocal effect chain, adjusted presets, hosted state and nested sampled devices. Render all four media combinations and reopen a destination with audible media after template replacement per FR-003, FR-006, FR-009, SC-001, SC-002, SC-007 and T011
- [x] T052 Extend routing fixtures to two distinct guitar sends with zero, one and two matching returns. Exercise nested groups, MIDI, sidechains, rejected cycles, independent edits to two copies, undo, redo and reopen per FR-005, US2/AC1–4, SC-003, SC-005 and T022–T023
- [x] T053 Replace whole-sample control-thread reads in TemplateMedia.Write with bounded transfers from stable sources. Verify cancellation, source lifetime, memory use and responsiveness with long recordings per plan technical context and T014
- [x] T054 Distinguish missing and ambiguous endpoints in TemplateRoutes.cs and report the affected source, route and resulting disconnection or Master fallback in one localized warning. Assert the message for both cases per FR-005 and SC-005
- [ ] T055 Verify two same-name templates in separate folders after restart through Browser drag and both insertion menus. Cover keyboard navigation, selection, placement, cancellation, folder operations and missing-media confirmation in all four themes. Record actual interactive results in quickstart.md per FR-004, FR-008, FR-010, FR-011, SC-006, T010, T027–T028, T036 and T041 (partial)
- [x] T056 Extract pure route matching and placement policy into Nota.Application and save-dialog state into Nota.Presentation. Keep storage and engine adapters in Infrastructure and test the policies independently per plan source structure 2 and 4, T018 and T025

## Phase 9: Convergence

- [ ] T057 **CRITICAL** Resolve or document the upstream resolution of strict preset failures starting in MidiNoteBook.h without weakening warning settings. Verify dev, dev-cpp, dev-asan including runtime tests, release and scripts/build-win.ps1 on the final tree. Record results alongside the green Linux build in quickstart.md per Constitution IV and IX, T034–T035 and T046 (partial)
- [X] T058 Capture the destination revision and intended placement before asynchronous reads in TrackTemplateStore.InsertAsync. Recheck both before restore, including after missing-media confirmation. Test moving or reparenting the anchor within the same project while awaiting confirmation and assert stale rejection with no insertion per plan decision 3, FR-004, FR-007 and T020
- [X] T059 Complete capacity and device-state validation in TemplateValidation.cs and TemplateRestore.cs. Exercise a malformed nested rack payload and an exceeded engine limit, reject silent loader fallback and preserve the confirmed missing-media path per FR-003, FR-007, SC-004 and T049
- [X] T060 Extend TrackInsertionTests.cs and TrackTemplateMediaTests.cs to count zero graph publications on late failure and one on success. Verify staged samples and plug-ins are released and selection, existing tracks, clipboard and both history stacks survive failure per plan technical context, FR-007, T003 and T047
- [X] T061 Render distinguishable MIDI and sidechain signals in TemplateRoutingTests.cs before and after project reopen. Change one copy and verify the other responds only to its own sources, including after undo and redo per FR-005, FR-006, SC-003 and T023
- [ ] T062 Start with an empty library, save Electric/Rhythm and Acoustic/Rhythm, restart and insert each through Browser drag and both menus. Verify keyboard access, placement inside and outside groups, selection after cancellation, missing-media choices, replacement isolation and folder actions across four themes. Record observed Windows results in quickstart.md per US1/AC5–9, US3/AC1–2, FR-010–011, SC-006, T010, T028, T036, T041 and T055 (partial)

## Phase 10: Convergence

- [ ] T063 **CRITICAL** After the upstream EditorPreview.h and MidiNoteBook.h diagnostics are resolved, rerun strict dev, dev-cpp, dev-asan and release builds, ASan runtime tests and the standard build on the integrated tree. Record results in specs/164-track-templates/quickstart.md without relaxing warnings per Constitution IV and IX, T034, T041, T046 and T057 (partial)
- [ ] T064 Record outstanding interactive cases per theme in specs/164-track-templates/quickstart.md for T036, T055 and T062. Distinguish the confirmed Windows workflows and headless keyboard coverage from the same-name restart, replacement, group placement, cancellation, media choices, playback, rollback and reopen matrix (partial)

## Phase 11: Convergence

- [ ] T065 **CRITICAL** Record strict dev, dev-cpp, dev-asan and release results on the integrated engine and run ASan tests once strict compilation succeeds. Keep the passing standard Windows build distinct from the C4251 diagnostic in EditorPreview.h per Constitution IX and T063 (partial)
- [X] T066 **CRITICAL** Create specs/164-track-templates/mockup.html, link it from spec.md and obtain retrospective review. Record that implementation preceded the mockup requirement per Constitution VII
- [ ] T067 Reconcile the interactive checklist with the December 19 headless evidence and December 31 build. Identify any remaining scenarios requiring human confirmation or an agreed change to the verification plan per T036, T055, T062 and T064 (partial)
