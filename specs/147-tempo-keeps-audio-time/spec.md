# Feature Specification: Unwarped audio keeps its place in time when the BPM changes

**Feature Branch**: `feat/147-tempo-keeps-audio-time`

**Created**: 2026-12-23

**Status**: Draft

**Input**: [#1450](https://github.com/nota-daw/nota/issues/1450), first cause. "When you change
the BPM, audio clips on different tracks shift slightly so they're not in sync."

Clips with Warp on were the second cause and are fixed by
[#1451](https://github.com/nota-daw/nota/pull/1451); they are not part of this feature.

## Nota Context

**Feature area**:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`FEATURES.md`](../../FEATURES.md).

**Related specs**: [099](../099-master-tempo-automation/spec.md) (an edit of the Tempo lane
already keeps unwarped audio in time), [146](../146-tempo-hand-override/spec.md) (BPM by hand
over an automated tempo), [067](../067-take-lanes-comping/spec.md) (takes and their sections).

## Why

A clip with Warp off starts on a beat but plays at its natural speed. When the BPM changes, the
beat comes sooner or later while the sound does not change speed, so clips that start at
different beats move against each other. Measured with the user's steps: a section that starts
at beat 8 plays 33 ms early after 120 → 121 BPM, and 160 ms early after 120 → 125.

## Clarifications

### Session 2026-12-23

- Q: Which clips with Warp off keep their place in time? → A: All of them, as after an edit of the
  Tempo lane. Drum samples placed on beats with Warp off therefore leave the grid when the BPM
  changes; Warp on keeps a clip on its beat.

## User Scenarios & Testing

### User Story 1 - Aligned recordings stay aligned (Priority: P1)

A musician records the same song twice, aligns the takes by ear on two tracks and cuts one down
to a short section. They change the project BPM. Both tracks still play together.

**Why this priority**: This is the reported problem. The alignment is work done by hand, and
today it is lost without any notice.

**Independent Test**: Follow the steps of the issue, change the BPM and compare when the same
moment of the song sounds on both tracks.

**Acceptance Scenarios**:

1. **Given** two aligned clips with Warp off that start at different beats, **When** the BPM goes
   from 120 to 121 or to 125, **Then** they sound as far apart as before the change.
2. **Given** the same clips, **Then** their speed, pitch, length in seconds and trimmed edges are
   unchanged.
3. **Given** a clip split into adjoining pieces, **When** the BPM changes, **Then** the pieces
   still play as one, with no gap, overlap or click at the joins.
4. **Given** playback, **When** the BPM is dragged, **Then** the clips stay aligned with each
   other during the drag and after it.

---

### User Story 2 - Trying a tempo costs nothing (Priority: P1)

The musician tries several tempos and returns to the first one. Every clip is where it was.

**Why this priority**: A BPM change is not an undo step, so a position lost on the way could not
be brought back.

**Independent Test**: Note clip positions, drag the BPM through its range, return to the first
value, compare.

**Acceptance Scenarios**:

1. **Given** any project, **When** the BPM is changed many times and then set back, **Then** every
   clip is at its original position.
2. **Given** a clip edit made at 120 BPM, **When** the BPM is changed to 125 and the edit is undone
   or redone, **Then** aligned clips are still aligned at 125.
3. **Given** a project saved after a BPM change, **When** it is opened again, **Then** it plays the
   same.

---

### User Story 3 - Warp decides what follows the grid (Priority: P2)

A producer has MIDI and warped loops on the grid. They change the BPM and these stay together. A
clip that should follow the grid has Warp on; a clip with Warp off keeps its time.

**Why this priority**: MIDI and warped clips work today and must not become the price of story 1.

**Independent Test**: Place MIDI notes, a warped loop and drum hits, some with Warp on and some
with Warp off, on the same beats; change the BPM and compare.

**Acceptance Scenarios**:

1. **Given** MIDI clips and clips with Warp on, **When** the BPM changes, **Then** they stay on
   their beats, as now.
2. **Given** drum samples placed on beats, **When** the BPM changes, **Then** those with Warp on
   stay on their beats, and those with Warp off keep their time and leave the grid.

### Edge Cases

- A clip at the very start of the project stays there at every BPM.
- A clip with Warp off next to one with Warp on, on one track: they can overlap or leave a gap
  after the change, because only one of them moves on the grid. Neither is trimmed or deleted.
- Warp is switched on or off after a BPM change: the clip starts where it is at that moment, and
  follows the rule of its new state from then on.
- A clip moved by hand after a BPM change keeps its new place, not the one from before.
- The BPM can also change through tap tempo, MIDI Learn, Nota Remote, the assistant, a script or
  a launched scene: the rule is the same for all of them.
- Automation drawn on the track stays on its beats, so it moves against audio that keeps its time.
  A clip's own volume envelope and fades move with the clip.
- The BPM changes while audio is being recorded: the new recording lands where it was played in time.
- A frozen audio track whose clips all have Warp off keeps its time too, at its own pitch and speed.
  One that also holds clips with Warp on behaves as before this feature until it is frozen again.
- Opening a project sets its BPM: that is not a change, and no clip moves.
- Session clips start on launch and have no place in the arrangement, so nothing changes for them.

## Requirements

### Functional Requirements

- **FR-001**: When the project BPM changes, every clip that FR-002 covers MUST keep its start in
  seconds from the start of the project. Its place in bars and beats changes instead.
- **FR-002**: The rule of FR-001 covers every arrangement audio clip with Warp off, whether
  recorded, imported or a one-shot sample.
- **FR-003**: Clips with Warp on, MIDI clips, track automation, sections, markers and the loop
  MUST stay on their beats.
- **FR-004**: Clip sound MUST NOT change: same speed, pitch, source range, fades and envelope.
- **FR-005**: Repeated BPM changes MUST NOT accumulate error: the same BPM gives the same positions.
- **FR-006**: Undo and redo of an edit made at another BPM MUST place the covered clips at the
  right time for the current BPM. The BPM change itself stays outside undo, as now.
- **FR-007**: Takes and the sections chosen from them MUST move together with the recording.
- **FR-008**: The rule MUST hold for every way to change the BPM, playing or stopped.
- **FR-009**: The arrangement MUST show clips where they sound, during a BPM drag too.
- **FR-010**: Existing projects MUST open with every clip where it was saved.
- **FR-011**: While the BPM is taken over by hand from the Tempo lane, clips MUST stay on their
  beats, as specs/146 (FR-005, SC-003) requires, so that giving the tempo back restores them.

## Success Criteria

- **SC-001**: With the steps of the issue, the two tracks are at most 1 ms further apart after
  120 → 121 and 120 → 125 BPM than before (today: 33 ms and 160 ms).
- **SC-002**: After 100 BPM changes and a return to the first BPM, every clip is within one audio
  sample of its original position.
- **SC-003**: MIDI and warped clips sound on the same beats as before this feature at every BPM.
- **SC-004**: Dragging the BPM in a project with 200 audio clips causes no dropouts that the same
  drag does not cause today.

## Assumptions

- The BPM field works as an edit of the Tempo lane does (specs/099), so the two ways to set a
  tempo treat unwarped audio alike.
- Drum parts built from separate samples with Warp off leave the grid on a BPM change. This is the
  accepted cost of one plain rule, and the release notes and the manual have to say so.
- FR-011 means the reported shift can still be heard while an automated tempo is taken over. It is
  temporary there, and changing specs/146 is out of scope.
- No new control is planned, so no mockup is needed.
- Turning Warp on automatically, and marking clips that ignore the tempo, are out of scope.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] New source files carry the AGPL-3.0-only SPDX header
- [ ] No new dependency
- [ ] Audio thread: clips are placed off it and published as a snapshot; no alloc, lock or I/O added (AR-4, AR-5, AR-6)
- [ ] Managed/native crossings only through the C ABI (AR-7)
- [ ] Native readability and architecture gates hold; `clang-format` run on modified native files
- [ ] `tests/Nota.SmokeTest` extended: the issue's steps, return to the first BPM, undo at another BPM
- [ ] `CHANGELOG.md` `[Unreleased]`, `FEATURES.md` and the user docs updated
- [ ] UI change → none (see Assumptions)
