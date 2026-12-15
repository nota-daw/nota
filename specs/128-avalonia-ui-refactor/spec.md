# Feature Specification: Refactor the Avalonia desktop UI

**Feature Branch**: `refactor/avalonia-ui-1247`

**Created**: 2026-12-12

**Status**: Program scope and final acceptance · execute one [delivery package](tasks.md) at a time

**Input**: [Issue #1247](https://github.com/nota-daw/nota/issues/1247) · Reduce duplicated UI behavior and give each editing decision one owner. Preserve musicians’ workflows while making rules independently testable.

## Nota Context

**Feature area**: Desktop interface and windows, managed app. Baseline [develop at 8cda905e](https://github.com/nota-daw/nota/tree/8cda905e3391dec2da928d4f3c29fe6c3385f5e4).

The main window currently infers editing intent from several controls. Two appearance settings repeat the same synchronization work. Device cards duplicate tab selection. A contributor should be able to locate and verify one decision without reconstructing the entire window.

Follow [architecture](../../ARCHITECTURE.md), [contribution rules](../../CONTRIBUTING.md), [Studio design](../../DESIGN.md) and [verification guidance](../../BUILD.md).

## Clarifications

### Session 2026-12-12
- Q: How deep should the refactor go? → A: Cover the entire Avalonia UI, separating oversized responsibilities and repeated behavior in stages.
- Q: How strictly should MVVM apply? → A: Use pragmatic MVVM with CommunityToolkit.Mvvm. Declarative C# views are allowed.
- Q: How should defects found during refactoring be handled? → A: Preserve behavior and fix confirmed defects in separate commits with regression tests.
- Q: Which tests are required? → A: Add unit and dependency architecture tests while retaining the smoke suite.
- Q: How will architectural drift be detected? → A: Document rules for contributors and agents, automate checks and permit documented exceptions.

## User Scenarios & Testing

These five stories cover six initial workflows. For every additional feature, a contributor must be able to identify the owner of a decision, exercise it independently and verify the corresponding musician workflow. Record the current behavior before moving the decision.

### User Story 1 - Keep the right editor open (Priority: P1)

As a musician I want selection changes to preserve my workspace and always identify the correct editing target.

**Why this priority** — Track selection, Session and clip editing interact in the same window. A stale target can direct edits to the wrong clip.

**Independent Test** — Use two tracks, two MIDI clips, an audio clip and an empty Session slot. Check the visible tab and actual edit target separately after each transition.

**Acceptance Scenarios**

1. **Given** docked Devices, **when** a filled Session slot is selected, **then** Devices stays visible and opening Clip shows the new slot.
2. **Given** docked Clip, **when** an empty Session slot is selected, **then** the previous editor is cleared and Pattern cannot edit the previous clip.
3. **Given** docked Pattern, **when** selection changes to an audio clip, **then** Clip opens for that audio clip.
4. **Given** a visible multi-clip editor, **when** track selection follows an existing multiple MIDI selection, **then** the editor keeps its selection and the usual track arming rule still runs.
5. **Given** a floating editor, **when** an unrelated track without a selected clip replaces its target, **then** the top pane clears and the device pane follows the new track.
6. **Given** docked Clip in Track mode, **when** another track has MIDI clips but no explicit selection or existing editor, **then** its first eligible MIDI clip opens.

### User Story 2 - Trust the latest sample search (Priority: P2)

As a musician comparing sounds I want the rows, reference sample and status to describe the same search.

**Why this priority** — Delayed searches may finish in a different order. This is a risk identified during review, pending reproduction.

**Independent Test** — Control completion order for searches A and B and repeat with a clear action during the first search.

**Acceptance Scenarios**

1. **Given** A then B, **when** B completes before A, **then** B owns the rows, reference and status even if A returns no hits.
2. **Given** a first pending search without an anchor, **when** the model receives ClearSimilar directly, **then** the folder list stays visible after completion. This is a model test only. In the desktop app clear an existing anchor while its replacement is pending. Keep the current UI.
3. **Given** the latest search returns no hits, **when** it completes, **then** only that search may show the existing empty-result feedback.
4. **Given** a pending search, **when** a replacement sample tree is applied or a sample is successfully revealed, **then** the new context survives a late result or error. A failed reveal leaves the pending request intact.

### User Story 3 - Keep appearance choices synchronized (Priority: P2)

As a musician I want the track header side and menu visibility to reflect the saved choices wherever I change them.

**Why this priority** — These controls exercise both direct changes and updates from outside Preferences.

**Independent Test** — Open Appearance twice in succession, change each supported setting and count saves and updates.

**Acceptance Scenarios**

1. **Given** saved choices, **when** opening or reselecting them, **then** no write occurs. A different choice saves once and survives reopening.
2. **Given** Appearance is open on Windows or Linux, **when** menu visibility changes from View, **then** its selector updates once with no extra save. On macOS the in-window menu selector remains absent.

### User Story 4 - Switch device pages consistently (Priority: P3)

As a sound designer I want Ceiling and Auto Filter to retain their distinct controls when I switch pages.

**Why this priority** — The two devices repeat the same selection behavior and can be reviewed together.

**Independent Test** — Open both cards, visit each tab, return to the first tab and compare each state with the baseline.

**Acceptance Scenarios**

1. **Given** both devices, **when** one changes pages, **then** exactly one tab in that card is highlighted, its content and extra controls agree, and the other card is unchanged.
2. **Given** adjusted parameters, **when** switching pages, **then** the values persist and navigation creates no parameter edits.

### User Story 5 - Preserve editing gestures during playback (Priority: P3)

As a musician I want the result of a group move or note stretch to match the preview, with reliable cancellation and undo.

**Why this priority** — Timing and platform input differences make these changes sensitive. Each gesture can be verified separately.

**Independent Test** — Replay a group move and a note stretch independently against the same saved project, first stopped and then playing.

**Acceptance Scenarios**

1. **Given** a group move, **when** a required destination is out of range or incompatible, **then** the entire vertical shift is zero. A valid shift matches the preview.
2. **Given** linked partners, **when** moving, **then** the linked partners that stay on their tracks do not constrain the shift. Copying checks their destinations and rejects group rows.
3. **Given** selected notes across clips, **when** stretching and cancelling, **then** positions, lengths and clip ownership return to their original values. Committing matches the last preview and one Undo restores the originals.

### Edge Cases

- If the search behavior differs from Story 2, reproduce the discrepancy before treating it as a bug.
- Check deactivation during drag separately from normal button release on macOS. Normal release must still commit.
- Clear a search before any reference sample has appeared. A delayed result must remain discarded.
- Reopen Preferences after a change and check that closed windows no longer receive updates.

## Requirements

### Functional Requirements

- **FR-001** — Contributors must be able to verify all six Detail decisions from selection and workspace state without opening a window. One decision must describe both visible panel and target.
- **FR-002** — The latest search or clear action must govern results, reference and status together, independently of folder listing. Applying a replacement tree and successful reveal also invalidate the prior search.
- **FR-003** — Each of the two Appearance choices must have one owner for synchronization and persistence across all supported entry points.
- **FR-004** — Both cards must share one tab selection rule while retaining independent selection, content and parameter values.
- **FR-005** — Preview and commit must use the same group destination rules and the same note stretch calculations. Each calculation must be testable without pointer input.
- **FR-006** — Each extracted rule must declare its inputs and be verifiable without starting the audio engine or resolving application-wide services.
- **FR-007** — Preserve playback, focus, interaction, saved projects and undo behavior. Apply the defect policy in FR-010 to the search scenarios as well.
- **FR-008** — Inventory every desktop feature and shared component. Assign each decision a single owner, remove duplicated rules and separate unrelated responsibilities. Record why an area already meets the rules if it needs no change.
- **FR-009** — View models own screen state and commands. Dedicated services own business rules. Coordinators sequence cross-screen actions. Views own drawing, focus, pointer capture, gesture mechanics and visual feedback. Editing decisions remain independently testable.
- **FR-010** — Record reproduction steps and expected behavior before correcting any confirmed defect. Isolate each fix from structural moves in its own commit with a regression test. Leave unconfirmed behavior unchanged.
- **FR-011** — Cover view models, services, coordinators and editing logic with independent unit tests for normal and applicable edge cases. Enforce permitted dependency directions with architecture tests. Keep existing end-to-end smoke checks. As each component changes, migrate suitable legacy assertions to xUnit and separate the corresponding smoke and headless scenarios into feature suites. Preserve integration coverage and command-line entry points.
- **FR-012** — Keep ARCHITECTURE.md and AGENTS.md aligned. Automate dependency, complexity, class size and duplication checks. Measure each logical class across all partial declarations. Define reproducible thresholds and comparison rules during planning. Exceptions identify the exact rule, target, justification and review condition.

### Key Entities

- **Workspace selection** — Visible tab, docked or floating placement, selected tracks, clips or slot, editing mode and current target.
- **Search intent** — Most recent requested sample or clear action, with its associated result and feedback.
- **Gesture** — Original selection, proposed change and final outcome, either committed or cancelled.

## Success Criteria

### Measurable Outcomes

Across all stories, FR-008 through FR-012 correspond in order to SC-007 through SC-011. These criteria also apply to features outside the six initial workflows.

- **SC-001** — All six Detail transitions pass independently and in the desktop app. A reviewer can point to one decision for each transition.
- **SC-002** — B1–B4 pass with controlled completion order and zero stale updates. Desktop checks cover only actions available in the UI.
- **SC-003** — The two appearance controls each save once per actual user change and zero times on initial display or external synchronization, including after reopening.
- **SC-004** — All six device tabs match baseline content and highlighting. Review confirms one shared selection rule and zero device parameter edits during navigation.
- **SC-005** — All gesture scenarios pass stopped and playing. Record before/after frame times and audio dropouts on the same machine and project. Apply the same matched comparison to all changes touching playback, frame delivery, meters, scopes or polling. Investigate any sustained slowdown or new dropout before accepting the slice.
- **SC-006** — Each of the six areas (Detail, search, Appearance, tabs, move, stretch) has independent checks and one identifiable owner for its decision. Each can be reviewed without requiring another area to change.
- **SC-007** — Every inventory entry has a reviewed disposition, a named owner for its decisions and evidence of behavior checks. No unassessed area remains when the issue closes.
- **SC-008** — For each changed feature, reviewers can trace input to a single decision and its visible result. No business rule requires a live window. Purely visual controls need no artificial state model.
- **SC-009** — Every intentional behavior difference links to a confirmed defect, a separate fix commit and a test shown to fail before the fix and pass afterwards.
- **SC-010** — Each inventoried area links its applicable rules to unit tests. A deliberately forbidden dependency is detected in a controlled test. Unit, architecture and existing smoke suites pass before acceptance. Each migrated case has equivalent observed coverage and a traceable destination. Both legacy entry points delegate the reviewed feature scenarios to named suites. Focused switches still run their intended checks and propagate failures.
- **SC-011** — Controlled violations produce actionable findings for all four checks. Splitting a class across files cannot hide its size. A documented exception covers only its named target and rule. Each finding at completion is resolved or covered by a reviewed exception.

## Assumptions

Detail comes first. Coverage extends to all desktop features in Nota.App and Nota.Presentation, including auxiliary windows, shared controls, Mixer, Session, Modular, device and rack editors, transport and input. Each can be reviewed independently. Compare behavior against the recorded baseline for the area being changed and account for intervening changes on develop.

Scope excludes visual redesign, framework migration, wholesale file moves as a goal, saved project format changes and engine changes. Verification requires representative projects, controllable search completion and supported desktops for platform checks. Any new testing or analysis dependency follows the repository license review.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
