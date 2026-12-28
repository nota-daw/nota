# Delivery map and final acceptance · #1247

**Start with [001](slices/001-runners/spec.md).** This file indexes the program. Only the final section contains executable parent tasks. Use the child task list for its PR. [Switching and verification](quickstart.md) · [Program plan](plan.md) · [Acceptance criteria](spec.md) · [CI protocol](contracts/ci.md).

Each directory has a local specification, plan and task sequence starting at T001. Identify work as package number plus local task ID, e.g. 005/T003. The former IDs from 8e102781 are historical references only. A range shared by several packages means that they partition the former area. Count a former item as covered only after every relevant subdecision has evidence. Do not check off old tasks or copy their gates into a new work queue.

## Dependency order

Land 001–004 in order, then 005 as the first desktop change. Packages 006–010 have independent acceptance. Later rows name their prerequisites. A path assignment identifies final review ownership, not exclusive edit rights. Pilot PRs register their own decisions. Later owners verify the residual decisions against the integrated code. Coordinate edits to shared partials, runner registration and baseline reductions. Serialize changes to the same registry file. Each PR must satisfy its own checks, include Refs #1247 and receive a child Converged result.

For 005–063 apply the [existing test review](delivery.md#existing-test-review) during characterization and verification, including when a component already has a suitable xUnit test.

| Package and objective | Needs | Former scope | Review paths | Local work |
|---|---|---|---:|---|
| [001](slices/001-runners/spec.md) Run managed checks without starting the DAW | — | T001–T005 | tooling | [Plan](slices/001-runners/plan.md) · [7 tasks](slices/001-runners/tasks.md) |
| [002](slices/002-quality-bootstrap/spec.md) Measure architecture debt on a pinned base | [001](slices/001-runners/spec.md) | T006–T018 | tooling | [Plan](slices/002-quality-bootstrap/plan.md) · [16 tasks](slices/002-quality-bootstrap/tasks.md) |
| [003](slices/003-quality-report/spec.md) Compare candidate findings against trusted history | [002](slices/002-quality-bootstrap/spec.md) | T019–T020 | tooling | [Plan](slices/003-quality-report/plan.md) · [6 tasks](slices/003-quality-report/tasks.md) |
| [004](slices/004-quality-enforce/spec.md) Enforce approved limits on all three platforms | [003](slices/003-quality-report/spec.md) | T021–T022 | tooling | [Plan](slices/004-quality-enforce/plan.md) · [4 tasks](slices/004-quality-enforce/tasks.md) |
| [005](slices/005-detail/spec.md) Follow selection without losing the active editor | [004](slices/004-quality-enforce/spec.md) | T023–T031 | pilot | [Plan](slices/005-detail/plan.md) · [10 tasks](slices/005-detail/tasks.md) |
| [006](slices/006-search/spec.md) Publish only the current sample search | [005](slices/005-detail/spec.md) | T032–T038 | pilot | [Plan](slices/006-search/plan.md) · [9 tasks](slices/006-search/tasks.md) |
| [007](slices/007-appearance/spec.md) Keep Appearance preferences synchronized | [005](slices/005-detail/spec.md) | T039–T045 | pilot | [Plan](slices/007-appearance/plan.md) · [8 tasks](slices/007-appearance/tasks.md) |
| [008](slices/008-tabs/spec.md) Share tab selection between Ceiling and Auto Filter | [005](slices/005-detail/spec.md) | T046–T052 | pilot | [Plan](slices/008-tabs/plan.md) · [8 tasks](slices/008-tabs/tasks.md) |
| [009](slices/009-group-move/spec.md) Keep linked clip movement consistent | [005](slices/005-detail/spec.md) | T053, T055–T058, T062 | pilot | [Plan](slices/009-group-move/plan.md) · [8 tasks](slices/009-group-move/tasks.md) |
| [010](slices/010-stretch/spec.md) Stretch notes across clips and undo reliably | [005](slices/005-detail/spec.md) | T054–T055, T059–T062 | pilot | [Plan](slices/010-stretch/plan.md) · [9 tasks](slices/010-stretch/tasks.md) |
| [011](slices/011-editor-host/spec.md) Transfer editor ownership between hosts | [005](slices/005-detail/spec.md) | T063–T064 | 3 | [Plan](slices/011-editor-host/plan.md) · [6 tasks](slices/011-editor-host/tasks.md) |
| [012](slices/012-bindings/spec.md) Own feature subscriptions for one window | [005](slices/005-detail/spec.md), [011](slices/011-editor-host/spec.md) | T065–T066, T069 | 4 | [Plan](slices/012-bindings/plan.md) · [7 tasks](slices/012-bindings/tasks.md) |
| [013](slices/013-commands/spec.md) Route menu and palette commands once | [005](slices/005-detail/spec.md) | T065, T067, T069 | 12 | [Plan](slices/013-commands/plan.md) · [6 tasks](slices/013-commands/tasks.md) |
| [014](slices/014-startup/spec.md) Keep startup and shutdown ownership explicit | [005](slices/005-detail/spec.md) | T065, T068–T069 | 13 | [Plan](slices/014-startup/plan.md) · [6 tasks](slices/014-startup/tasks.md) |
| [015](slices/015-project-open/spec.md) Protect project edits during open and save | [005](slices/005-detail/spec.md) | T070–T071, T073 | 8 | [Plan](slices/015-project-open/plan.md) · [5 tasks](slices/015-project-open/tasks.md) |
| [016](slices/016-recovery/spec.md) Recover the right project revision | [005](slices/005-detail/spec.md) | T070–T071, T073 | 5 | [Plan](slices/016-recovery/plan.md) · [6 tasks](slices/016-recovery/tasks.md) |
| [017](slices/017-imports/spec.md) Keep import and conversion atomic | [005](slices/005-detail/spec.md) | T070, T072–T073 | 5 | [Plan](slices/017-imports/plan.md) · [6 tasks](slices/017-imports/tasks.md) |
| [018](slices/018-render/spec.md) Release render ownership on every exit | [005](slices/005-detail/spec.md) | T070, T072–T073 | 5 | [Plan](slices/018-render/plan.md) · [8 tasks](slices/018-render/tasks.md) |
| [019](slices/019-transport/spec.md) Preserve transport timing and audio-device status | [005](slices/005-detail/spec.md), [012](slices/012-bindings/spec.md), [018](slices/018-render/spec.md) | T074–T077 | 12 | [Plan](slices/019-transport/plan.md) · [10 tasks](slices/019-transport/tasks.md) |
| [020](slices/020-file-browse/spec.md) Keep location and preview in sync | [006](slices/006-search/spec.md) | T078–T079, T081 | 4 | [Plan](slices/020-file-browse/plan.md) · [6 tasks](slices/020-file-browse/tasks.md) |
| [021](slices/021-library/spec.md) Preserve browser library filters and expansion | [006](slices/006-search/spec.md) | T078, T080–T081 | 5 | [Plan](slices/021-library/plan.md) · [6 tasks](slices/021-library/tasks.md) |
| [022](slices/022-connections/spec.md) Apply device and connection changes once | [007](slices/007-appearance/spec.md) | T082–T083, T086 | 7 | [Plan](slices/022-connections/plan.md) · [6 tasks](slices/022-connections/tasks.md) |
| [023](slices/023-downloads/spec.md) Keep scans and downloads scoped to their owner | [007](slices/007-appearance/spec.md) | T082, T084, T086 | 11 | [Plan](slices/023-downloads/plan.md) · [6 tasks](slices/023-downloads/tasks.md) |
| [024](slices/024-localization/spec.md) Keep language and editing preferences stable | [007](slices/007-appearance/spec.md) | T082, T085–T086 | 6 | [Plan](slices/024-localization/plan.md) · [6 tasks](slices/024-localization/tasks.md) |
| [025](slices/025-display/spec.md) Keep appearance and graphics lifecycle distinct | [007](slices/007-appearance/spec.md) | T082, T085–T086 | 10 | [Plan](slices/025-display/plan.md) · [6 tasks](slices/025-display/tasks.md) |
| [026](slices/026-device-chain/spec.md) Keep one undo boundary for chain operations | [008](slices/008-tabs/spec.md) | T087–T088, T094 | 18 | [Plan](slices/026-device-chain/plan.md) · [6 tasks](slices/026-device-chain/tasks.md) |
| [027](slices/027-rack/spec.md) Keep the selected nested rack target | [008](slices/008-tabs/spec.md) | T087, T089, T094 | 14 | [Plan](slices/027-rack/plan.md) · [6 tasks](slices/027-rack/tasks.md) |
| [028](slices/028-chips/spec.md) Share effect chips without losing MIDI Learn | [008](slices/008-tabs/spec.md) | T087, T090, T094 | 3 | [Plan](slices/028-chips/plan.md) · [6 tasks](slices/028-chips/tasks.md) |
| [029](slices/029-instrument-tabs/spec.md) Keep instrument tab semantics independent | [008](slices/008-tabs/spec.md) | T087, T091, T094 | 2 | [Plan](slices/029-instrument-tabs/plan.md) · [6 tasks](slices/029-instrument-tabs/tasks.md) |
| [030](slices/030-mosaic/spec.md) Separate Mosaic card construction from sample state | [008](slices/008-tabs/spec.md) | T087, T092, T094 | 4 | [Plan](slices/030-mosaic/plan.md) · [6 tasks](slices/030-mosaic/tasks.md) |
| [031](slices/031-aurora/spec.md) Isolate Aurora modulation and refresh ownership | [008](slices/008-tabs/spec.md) | T087, T092, T094 | 1 | [Plan](slices/031-aurora/plan.md) · [7 tasks](slices/031-aurora/tasks.md) |
| [032](slices/032-twin/spec.md) Keep Twin controls bound to the intended parameter | [008](slices/008-tabs/spec.md) | T087, T092, T094 | 1 | [Plan](slices/032-twin/plan.md) · [5 tasks](slices/032-twin/tasks.md) |
| [033](slices/033-sampler/spec.md) Keep sampler slice selection and wave rendering consistent | [008](slices/008-tabs/spec.md) | T087, T093–T094 | 6 | [Plan](slices/033-sampler/plan.md) · [8 tasks](slices/033-sampler/tasks.md) |
| [034](slices/034-instruments/spec.md) Keep instrument factories and bindings independent | [008](slices/008-tabs/spec.md) | T087, T093–T094 | 17 | [Plan](slices/034-instruments/plan.md) · [6 tasks](slices/034-instruments/tasks.md) |
| [035](slices/035-midi-cards/spec.md) Preserve MIDI effect mappings | [008](slices/008-tabs/spec.md) | T087, T093–T094 | 10 | [Plan](slices/035-midi-cards/plan.md) · [6 tasks](slices/035-midi-cards/tasks.md) |
| [036](slices/036-dynamics/spec.md) Preserve dynamics and equalizer parameter semantics | [008](slices/008-tabs/spec.md) | T087, T093–T094 | 9 | [Plan](slices/036-dynamics/plan.md) · [8 tasks](slices/036-dynamics/tasks.md) |
| [037](slices/037-effects/spec.md) Separate effect layouts from parameter refresh | [008](slices/008-tabs/spec.md) | T087, T093–T094 | 19 | [Plan](slices/037-effects/plan.md) · [6 tasks](slices/037-effects/tasks.md) |
| [038](slices/038-card-context/spec.md) Own refresh registrations per card | [008](slices/008-tabs/spec.md) | T087, T093–T094 | 6 | [Plan](slices/038-card-context/plan.md) · [8 tasks](slices/038-card-context/tasks.md) |
| [039](slices/039-lane-edit/spec.md) Keep clip edits and takes reversible | [009](slices/009-group-move/spec.md) | T095, T097–T098 | 6 | [Plan](slices/039-lane-edit/plan.md) · [8 tasks](slices/039-lane-edit/tasks.md) |
| [040](slices/040-automation/spec.md) Keep automation targets stable | [009](slices/009-group-move/spec.md) | T095, T097–T098 | 5 | [Plan](slices/040-automation/plan.md) · [7 tasks](slices/040-automation/tasks.md) |
| [041](slices/041-timeline/spec.md) Separate track projection and viewport state | [009](slices/009-group-move/spec.md) | T095–T096, T098 | 15 | [Plan](slices/041-timeline/plan.md) · [8 tasks](slices/041-timeline/tasks.md) |
| [042](slices/042-expression/spec.md) Preserve controller lane and expression ownership | [010](slices/010-stretch/spec.md) | T099, T101–T102 | 7 | [Plan](slices/042-expression/plan.md) · [8 tasks](slices/042-expression/tasks.md) |
| [043](slices/043-note-edit/spec.md) Preserve multi-clip note ownership and audition | [010](slices/010-stretch/spec.md) | T099–T100, T102 | 8 | [Plan](slices/043-note-edit/plan.md) · [8 tasks](slices/043-note-edit/tasks.md) |
| [044](slices/044-waveform/spec.md) Keep warp and trim aligned with source audio | [009](slices/009-group-move/spec.md), [010](slices/010-stretch/spec.md) | T103–T104, T106 | 8 | [Plan](slices/044-waveform/plan.md) · [8 tasks](slices/044-waveform/tasks.md) |
| [045](slices/045-pattern/spec.md) Bind step edits to the active target | [009](slices/009-group-move/spec.md), [010](slices/010-stretch/spec.md) | T103, T105–T106 | 9 | [Plan](slices/045-pattern/plan.md) · [6 tasks](slices/045-pattern/tasks.md) |
| [046](slices/046-clip-tools/spec.md) Preserve editor tool and reference selection | [009](slices/009-group-move/spec.md), [010](slices/010-stretch/spec.md) | T103, T105–T106 | 17 | [Plan](slices/046-clip-tools/plan.md) · [6 tasks](slices/046-clip-tools/tasks.md) |
| [047](slices/047-session/spec.md) Separate launch state from grid rendering | [005](slices/005-detail/spec.md) | T107–T109 | 6 | [Plan](slices/047-session/plan.md) · [8 tasks](slices/047-session/tasks.md) |
| [048](slices/048-mixer/spec.md) Preserve routing and meter lifetimes | [005](slices/005-detail/spec.md) | T110–T112 | 9 | [Plan](slices/048-mixer/plan.md) · [9 tasks](slices/048-mixer/tasks.md) |
| [049](slices/049-modular/spec.md) Preserve global graph routes and hidden polling | [005](slices/005-detail/spec.md) | T113–T115 | 13 | [Plan](slices/049-modular/plan.md) · [8 tasks](slices/049-modular/tasks.md) |
| [050](slices/050-controllers/spec.md) Preserve controller dispatch order | [005](slices/005-detail/spec.md) | T116–T117, T119 | 23 | [Plan](slices/050-controllers/plan.md) · [8 tasks](slices/050-controllers/tasks.md) |
| [051](slices/051-keys/spec.md) Release held input on focus changes | [005](slices/005-detail/spec.md) | T116, T118–T119 | 8 | [Plan](slices/051-keys/plan.md) · [6 tasks](slices/051-keys/tasks.md) |
| [052](slices/052-assistant/spec.md) Keep confirmation and request state independent | [005](slices/005-detail/spec.md) | T120–T121, T123 | 12 | [Plan](slices/052-assistant/plan.md) · [6 tasks](slices/052-assistant/tasks.md) |
| [053](slices/053-external/spec.md) Preserve external refresh boundaries | [005](slices/005-detail/spec.md) | T120, T122–T123 | 6 | [Plan](slices/053-external/plan.md) · [6 tasks](slices/053-external/tasks.md) |
| [054](slices/054-values/spec.md) Preserve numeric input and gesture boundaries | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124–T125, T127 | 17 | [Plan](slices/054-values/plan.md) · [6 tasks](slices/054-values/tasks.md) |
| [055](slices/055-meters/spec.md) Control meter and spectrum redraw lifetime | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124–T125, T127 | 9 | [Plan](slices/055-meters/plan.md) · [8 tasks](slices/055-meters/tasks.md) |
| [056](slices/056-curves/spec.md) Keep filter and EQ coordinates accurate | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124–T125, T127 | 16 | [Plan](slices/056-curves/plan.md) · [8 tasks](slices/056-curves/tasks.md) |
| [057](slices/057-synth-views/spec.md) Retain instrument visual feedback | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124–T125, T127 | 19 | [Plan](slices/057-synth-views/plan.md) · [8 tasks](slices/057-synth-views/tasks.md) |
| [058](slices/058-midi-views/spec.md) Preserve MIDI visualization boundaries | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124–T125, T127 | 11 | [Plan](slices/058-midi-views/plan.md) · [6 tasks](slices/058-midi-views/tasks.md) |
| [059](slices/059-effect-views/spec.md) Keep effect visualizers isolated | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124–T125, T127 | 18 | [Plan](slices/059-effect-views/plan.md) · [8 tasks](slices/059-effect-views/tasks.md) |
| [060](slices/060-themes/spec.md) Apply themes without losing live resources | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md) | T124, T126–T127 | 13 | [Plan](slices/060-themes/plan.md) · [6 tasks](slices/060-themes/tasks.md) |
| [061](slices/061-skins/spec.md) Keep skin and theme preview separate from persistence | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md), [060](slices/060-themes/spec.md) | T124, T126–T127 | 8 | [Plan](slices/061-skins/plan.md) · [6 tasks](slices/061-skins/tasks.md) |
| [062](slices/062-dialogs/spec.md) Keep auxiliary window lifetime and menus predictable | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md), [060](slices/060-themes/spec.md) | T124–T127 | 8 | [Plan](slices/062-dialogs/plan.md) · [6 tasks](slices/062-dialogs/tasks.md) |
| [063](slices/063-primitives/spec.md) Keep shared control semantics and localization stable | [007](slices/007-appearance/spec.md), [008](slices/008-tabs/spec.md), [060](slices/060-themes/spec.md) | T124–T127 | 20 | [Plan](slices/063-primitives/plan.md) · [7 tasks](slices/063-primitives/tasks.md) |

## Acceptance trace

| Parent criteria | Primary packages and verification |
|---|---|
| FR-001 / SC-001 | 005, 011, 012 · selection, hidden editors and host transfer |
| FR-002 / SC-002 | 006, 021 · B1–B4 with independent completion control |
| FR-003 / SC-003 | 007, 025, 061 · setting writes and preview |
| FR-004 / SC-004 | 008, 037 · two cards, six tabs, four themes |
| FR-005 / SC-005 | 009, 010 · both gesture traces and undo. Also 019, 048, 049 and every hot path in the performance matrix |
| FR-006 / SC-006 | 001 and 005–010 · independent checks for six decisions |
| FR-007 / SC-001 through SC-005 | 005–010, workflow replay in parent T004 |
| FR-008 / SC-007 | 001, 002 and 011–063 · path owners and final evidence in parent T002 |
| FR-009 / SC-008 | 004–063 · rule boundaries and retained decisions reviewed in parent T003 |
| FR-010 / SC-009 | 006 and every confirmed correction · before/after test, separate commit, evidence in parent T004 |
| FR-011 / SC-010 | 001–004 and all local checks · full platform runs in parent T011 |
| FR-012 / SC-011 | 002–004 · negative controls, exceptions, final checks in parent T001–T003 |

## Program closeout only

63 packages · 444 child tasks · [511 path assignments](ownership.tsv) · [Shared checks](delivery.md). Former T001–T127 are mapped above. The tasks below supersede T128–T139 in the same order except that debt is removed before final enforcement. The original release gates also apply to every child.

Packages 064–130 bring the architecture baseline to zero first. See the [debt plan](debt-plan.md).

Start only after all child reviews have passed. Re-run D1–D6, B1–B4, A1–A2, T1–T2 and G1–G3 on the integrated revision. For each local Converged result, link its package, merged SHA and verification evidence in the acceptance record.

## Phase 1 · Integrated acceptance

- [ ] T001 Review all findings in `tests/Nota.ArchitectureTests/Baseline.json` and `tests/Nota.ArchitectureTests/Exceptions.json`. Resolve remaining debt in focused changes or obtain bounded, reviewed exceptions. Require an empty temporary baseline and re-run all negative controls.
- [ ] T002 Reconcile `tests/Nota.ArchitectureTests/Inventory/` with the current tracked desktop tree and `specs/128-avalonia-ui-refactor/inventory.tsv`. Fail final validation on an unassigned path, mixed decision without an owner or missing verification evidence, including new files. Run --check --final as specified in contracts/ci.md and require the strict mode in `.github/workflows/ci.yml` on all three platforms from closure onward.
- [ ] T003 Compare `ARCHITECTURE.md` and `AGENTS.md` against enforced policy, check all changed dependencies, remove temporary dual paths and retire obsolete test-only adapters. Preserve named composition boundaries.
- [ ] T004 Run the full workflow and matched performance matrix in `specs/128-avalonia-ui-refactor/quickstart.md`. Index desktop results, before/after traces, resolved discrepancies and isolated defect commits in `specs/128-avalonia-ui-refactor/evidence/acceptance.md`. Require transport, Mixer and Modular workload evidence as well as both editor traces.
- [ ] T005 Verify FR-001 through FR-012 and SC-001 through SC-011 against actual case results in `specs/128-avalonia-ui-refactor/evidence/acceptance.md`. Retain outstanding failures as open work. For FR-011 / SC-010 reconcile the legacy-to-xUnit case mappings and inspect both Program.cs files for remaining inline feature scenarios. Verify focused and default routes, failure exits and removal of duplicate assertions. Return gaps to the owning package.

## Phase 2 · Nota release checks

- [ ] T006 Audit all new source files for the two-line AGPL-3.0-only SPDX header from `CONTRIBUTING.md`.
- [ ] T007 Verify licenses before introducing dependencies, update `LICENSES/third-party.md` and disclose additions in the PR. Record N/A if none.
- [ ] T008 Document each user-visible correction under Unreleased in `CHANGELOG.md`. Record N/A for purely structural changes.
- [ ] T009 For changed capabilities, update `FEATURES.md`, manual pages and shortcuts through nota-features, nota-docs and nota-shortcuts as applicable. Record N/A with reason otherwise.
- [ ] T010 Verify unchanged native behavior and ABI against `ARCHITECTURE.md`. Mark engine-test extension N/A for this managed-only scope. If engine behavior must change, stop that slice for scope review and extend `tests/Nota.SmokeTest/Program.cs` before accepting any approved change.
- [ ] T011 Run `scripts/build.sh` on macOS/Linux and `scripts/build-win.ps1` on Windows. Require native, managed, unit, architecture and smoke success and preserve existing headless checks. Link platform results in `specs/128-avalonia-ui-refactor/evidence/acceptance.md`.
- [ ] T012 Run parent convergence only after `specs/128-avalonia-ui-refactor/evidence/acceptance.md` links evidence for every child in the delivery map. Resolve remaining gaps and require Converged before final submission.
