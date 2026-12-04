# Implementation plan

## Technical context

Nota uses the Avalonia ArrangementView and .NET 10 managed editing ports over the C ABI to the C++20 engine. Extend the existing Arrangement lanes and track height state. Reuse the existing move-block placement solver, engine edit transactions, snapshot refresh and project persistence. The zoom change is view-only. Linked looping changes the engine's clip model, persistence, Arrangement rendering, editors and playback scheduling.

## Constitution check

- Approved scope comes from #1162. Work on `feat/arrangement-linked-workflow-1162` starts at develop.
- Keep managed/native boundaries in the existing C ABI. Build shared-source and loop-lifetime changes on the control thread and publish immutable snapshots. Realtime layout, allocation and locking stay off the audio thread. Use Transport's musical timing and existing audio rendering paths.
- Keep JUCE and system headers private, add no dependencies and run the native format and build gates when native sources change.
- Update the changelog, capabilities, shortcut reference and user docs alongside each delivered capability.

## Implementation order

1. Add continuous track-height scaling and its pointer anchor through the existing row geometry and frame-coalesced relayout. Give Ctrl+Alt+wheel precedence over Ctrl+wheel horizontal zoom, and keep the existing row-seam drag.
2. Extend press-pending handling and group preview to distinguish the primary modifier, primary plus Shift, and ordinary movement. Add an atomic independent copy-at-placement edit using the engine's existing clip clone representation. Expose it to both the drag-preview commit and regression tests without routing through the user's clipboard.
3. Add stable linked content identity. Store shared source data and instance properties separately through project snapshots, undo, the C ABI and JSON. Existing clips load as unique instances. Resolve source edits coherently through both the audio clip editor and piano roll.
4. Schedule bounded repetitions from loop start, loop end, playback offset and instance duration. Clamp partial occurrences, handle MIDI transport discontinuities and use the same mapping in realtime and offline playback. Expose repeat bounds to the Arrangement and the editors.
5. Dispatch bottom-right looping, top-right audio release and intervening trim from consistent hover and drag hit tests. Add repeat preview, tooltip and link adornments. Implement Make Unique with an atomic split and clone for individual repeats.
6. Add independent region and instance controls, Slip, exact count, group management and crossfades. Verify on large arrangements and run the docs, native and managed gates.
