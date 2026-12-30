# Tasks: ARA2 plug-ins on audio clips

**Input**: [plan.md](plan.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/c-abi.md](contracts/c-abi.md)

`[P]`: can run beside its neighbours. Paths are under `src/native/nota.engine/modules` or `src/managed` unless given in full.

## Phase 1: Setup

- [X] T001 Pin `ARA_API` and `ARA_Library` 2.3.0 in `cmake/dependencies.cmake`; turn ARA on in `pluginhost` and `pluginscanner`
- [X] T002 [P] Licence row, note and text in `LICENSES/`; the Nix pin
- [X] T003 ARA test plug-in in `pluginhost/tests/AraProbe.cpp`

## Phase 2: Foundation

- [X] T004 `dsp/AraContracts.h` and `Device::araPlayer()`
- [X] T005 ARA document in `pluginhost/src/ara/`: sources, versions, regions, musical context, analysis
- [X] T006 Archives and the state container (R8)
- [X] T007 Region gate and output mixing in `PluginEffect` (R4, R5); host block flush on a jump (R6)
- [X] T008 `AudioClip::ara` and link upkeep on publish (R3)

## Phase 3: US1 and US3 – edit in place, keep arranging

- [X] T009 `engine/src/ara/AraOps`: clips to regions, loops, reverse, transpose, takes
- [X] T010 Gain curve and as-recorded clips in `RenderAraClips.cpp`; ARA device first in the chain
- [X] T011 Native tests: unchanged audio, positions, move, trim, split, copy, undo, unready clips

## Phase 4: US4 – projects

- [X] T012 C ABI and `Nota.Engine` API
- [X] T013 `AraId` in the project, format version, tests with the plug-in and without it
- [X] T014 Export, stems, freeze and bounce wait for analysis and can be cancelled

## Phase 5: US2 – interface

- [X] T015 Embedded editor in `pluginhost/src/ara/`: attach, size, viewport, clip, keys, close
- [X] T016 `NativeControlHost` wrapper in `Nota.App`: clipping, hiding under overlays, closing order
- [X] T017 S / L / ARA2 on the plug-in card; card or panel; own window
- [X] T018 **Edit in** in the clip menu; the plug-in follows the selected clip
- [X] T019 Clip mark and analysis bar; the missing plug-in's card

## Phase 6: US5 – stretching

- [X] T020 Warp spans as stretched regions; plug-ins that cannot stretch
- [X] T021 Warp section of the clip editor

## Phase 7: US6 – notes

- [X] T022 Notes to a new MIDI track under **Convert**

## Phase 8: Finish

- [X] T023 Smoke test and `--ara` UI test
- [X] T024 CHANGELOG, FEATURES, user manual (EN, RU), ARCHITECTURE
- [X] T025 `clang-format`, `scripts/build-win.ps1`, converge
- [X] T026 Screenshots and pull request

**Order**: phases 1 and 2 first. Phase 3 before 4 to 7, which are independent of each other except that T017 to T019 and T021 need T012.

## Converge

Compared spec, plan and code on 2026-12-28. Two gaps were found and closed:

- A clip the plug-in couldn't read had no sign of it. Its title now has a cross and the card says that it plays as recorded.
- SC-006 had no check. `--ara-window` now opens and closes the editor twenty times, half of them during an analysis, and closes the project in the middle of one.

Left out, not in the spec: the mockup's line "is analysing 2 clips" in the track header. The clip's bar and the card ("2 of 3 clips ready") show the same.

## Review

Found in the review of the pull request and checked in `--ara`, `--ara-window` or the unit tests:

- Whether the clips had been given to the plug-in was not tied to its document, which is a new one after a reload. No way to lose them was found (turning a track off and on, also by undo, plays the edits), but nothing ruled it out.
- Edits the plug-in couldn't read were replaced by the unedited version on the next save. So were edits in an archive format it doesn't know.
- Repetitions of a warped loop kept the tempo of the first one, and those after the 4096th were silent.
- An export could start while a plug-in that had just loaded was still analysing.
- Where an editor can't be cut to its place, one too large for it stayed hidden.
- On macOS the transport keys didn't reach Nota while an editor in the card had the focus. Only built there, not tried.
- Playing a track without clips hung Melodyne 5.4, and starting or stopping a take there then hung Nota: after about 63,000 frames without a region it doesn't return from a block. For a plug-in without clips the song now stands still. Found by trying it by hand; the probe goes silent in the same case.
- A copy of a clip that was turned off lost its edits when the project was saved: the plug-in only heard of versions that play.
- A copy of a clip shorter than 20 ms shared the edits of the original: the whole clip was within the tolerance for parts that meet.
- Notes to a new MIDI track: a note held over a warp marker or a tempo change came as two. Its pieces are joined when the plug-in says in both that the note goes on, so two notes that meet there stay two.
- Splitting a warped clip took 2.9 % more instructions than before (perf gate, `edit-warp-split`; the limit is 1 %): each clip has one more link to copy. The copies of a clip now share their warp markers instead of allocating them again, which saves more than the link costs.
- A plug-in moved from an audio track to the master, a bus or an instrument track, or into a rack, kept the role of playing clips.
- On Windows a text field of the plug-in lost the letters that are Nota's keys. A field is known by the caret it gives Windows; one that draws its own without it still loses them.
- Moving the plug-in to another track, or into a rack, left its editor with the old card.
- When the plug-in failed to store its edits, the project was saved without them and without a word. It now gets the last ones it stored or read, and saving says so.
- Every edit and undo did some of this work in projects without ARA (perf gate `edit-warp-split`).
