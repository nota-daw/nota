# Implementation tasks

The initial delivery is scoped in issue #1162. Follow-up requirements for shared audio edits,
MIDI event handling, editor selections, instance controls, crossfades, and broader verification
are tracked in #1163. The checklist below preserves the original plan and its checkpoints.

## Setup

- [x] T001 Verify approval, resolve the loop-handle location and prepare the feature worktree and spec.

## P0 — Track height zoom

- [x] T002 Implement pointer-anchored scaling using ArrangementView.Sizing.cs and ArrangementView.LaneControl.cs.
- [x] T003 Register the gesture in ShortcutLayout.cs and update the changelog, features and EN/RU docs.
- [x] T004 Exercise proportional scaling, height bounds, cursor anchoring and modifier conflicts in Arrangement UI tests.

## P0 — Independent duplicate placement

- [x] T005 Add undoable clone-at-placement using the engine clip-copy code, C ABI and the managed audio-engine port.
- [x] T006 Add modified body press and group preview in ArrangementView.LaneControl.cs. Commit with the existing block snap and track solver.
- [x] T007 Verify Ctrl-click selection, compatible tracks, atomic block placement, preserved properties, unique content and undo.

## P0 — Linked duplication and loops

- [ ] T008 Add source/instance representation, backward-compatible save/reopen and snapshot lifetime handling in the native model, managed ports and project serializers.
- [ ] T009 Connect the two editors and the linked duplicate arm to the shared model. Test source updates and independent instance state.
- [ ] T010 Implement linked repeat scheduling in the native Arrangement MIDI and audio paths, including partial repetitions and crossing MIDI notes. Verify realtime and export parity.
- [ ] T011 Implement repeat handle, indicators, tooltip, double-click routing and Make Unique in the Arrangement, with cross-zoom hit-area tests.

## P1 — Loop editing and management

- [ ] T012 Add independent loop bounds, selection-based loop creation, slip, offset reset and exact repeat count.
- [ ] T013 Add instance playback property editing, group selection, Make All Unique and Consolidate Loops.
- [ ] T014 Implement adjustable audio loop crossfades with offset and partial repeat edge tests.

## Integration and convergence

- [ ] T015 Update ShortcutLayout.cs, localization, CHANGELOG.md, FEATURES.md and Nota docs for each delivered capability.
- [ ] T016 Run the native format gate, platform build, managed UI and playback regressions. Compare large linked and manually duplicated arrangements.
- [ ] T017 Converge against the requirements and the verification scenarios.

T002 through T004 can be verified independently. T005 and T008 share the clip snapshot model, while playback and Arrangement rendering build on T008. P1 follows the P0 source, scheduling and gesture contracts.

T008 storage checkpoint. MIDI note payloads now share immutable snapshot backing and detach on write. Clip copy, MIDI trim, articulation, live recording, and Session slot-length checks cover this change. Persistent source IDs and linked edit propagation remain part of T008 and T009.
The Windows build, full smoke suite, scanner self-test, scan path checks and native public-header check passed with this checkpoint.

T008 and T009 source identity checkpoint. Optional source IDs now survive project save and reopen for Arrangement audio and MIDI clips. Independent placement, clipboard duplication and Session transfer clear the Arrangement source identity on the new clip. Linked MIDI note changes use one immutable payload across matching instances and one undo step, with a round-trip test covering ordinary and live edits. Creating link groups from the Arrangement gesture, sharing the remaining content edits and scheduling loop occurrences are still open.
The focused round-trip and live-edit tests and the isolated performance suite passed. The full smoke run from the source ID checkpoint reported one rack worker timing failure, which passed in the isolated retry.

T009 gesture checkpoint. Primary+Shift clip-body drag now creates linked audio or MIDI copies in one undoable placement. The engine reuses existing source IDs and assigns unused IDs to new groups. Clip labels show a link icon, and Make unique unlinks a whole clip while preserving its content and position. The focused test covers copy placement, undo, indicator state, save/reopen, and Make unique. Source-local linked trimming, additional shared edit types, loop playback and per-occurrence Make unique remain open.
Shortcut, palette, localization, MIDI trim, docs, and native header checks passed. The full Windows smoke run reported one rack worker timing failure, and the isolated performance suite passed on retry.
Track zoom scope is verified in the Arrangement headless test. The wheel chord resizes only a track header under the pointer and scales all tracks over the lanes, ruler, and blank space. The timeline zoom and clip copy tests still pass.
Track zoom eases from the visible height to the accumulated target over 120 ms. The headless test exercises the animation timer, anchor, scaling scope and wheel limits.
T010 timing checkpoint. ClipLoopRegion maps a requested instance-local span to source beats, with signed offset, wrap boundaries and a clipped final occurrence. Standalone C++20 checks pass for those cases, seeks and invalid ranges. Arrangement audio and MIDI rendering and offline export still need to consume the timing model.
T010 MIDI note checkpoint. The Arrangement instrument scheduler consumes loop occurrences, maps notes from source beats, clamps notes at repeat boundaries and schedules the final partial occurrence. The native render translation unit builds, and standalone tests cover fractional seams. Loop authoring and persistence, other MIDI lanes, and audio rendering remain open.
T010 and T011 interactive checkpoint. The bottom-right corner extends or shortens audio and MIDI repeats, and repeat marks plus source previews follow the drag. The loop region, duration and offset survive save and reopen for both media types. The focused Windows tests cover undo, a partial MIDI repeat from the corner, offline audio output across repeat boundaries and round-trip persistence. Remaining work includes shared audio edits, complete MIDI event and articulation handling, per-occurrence Make Unique and the P1 controls.
T011 repeat-isolation checkpoint. Make this repeat unique partitions the clip in one undoable edit and leaves the surrounding portions linked. MIDI content detaches on editing. Audio pieces retain the original source clock and fade envelope, including after project reload. Focused tests cover a middle MIDI repeat, a partial final audio repeat, undo, and a sample comparison before and after save/reopen.
T012 and T013 controls checkpoint. The Arrangement clip menu edits independent source bounds and offset, accepts a whole repeat count, resets phase and creates a loop from an Arrangement time selection. Alt-drag slips a looped clip with a cancellable preview and one undo step on release. Linked groups can be selected or unlinked together, and MIDI consolidation expands note occurrences including the partial tail. Creating loops from piano-roll note selections and audio-editor ranges, dedicated per-instance playback controls, crossfades and final parity/performance coverage remain open.
