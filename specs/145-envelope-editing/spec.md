<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Feature Specification: Envelope editing you can move, hear and bend

**Feature Branch**: `feat/145-envelope-editing`

**Created**: 2026-12-23

**Status**: Draft

**Mockup**: [`mockup.html`](mockup.html) — the three gestures, live, in both Studio themes, at rest / hover / dragging / at the limit (agreed 2026-12-23)

**Input**: Batch of issues [#264](https://github.com/nota-daw/nota/issues/264) (part 1; part 2
shipped with specs/138), [#117](https://github.com/nota-daw/nota/issues/117) and
[#319](https://github.com/nota-daw/nota/issues/319), milestone 0.63.2: drag a selected range of
an automation lane up or down, hear a clip envelope while a point is dragged, and bend the
attack, decay and release of an audio clip's ADSR.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio) — **main area**
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Where things stand today** *(for orientation, not a design)*:

- Shift-drag on an automation lane selects a time range. It can be copied, cut, pasted,
  duplicated and deleted, but not moved up or down.
- Dragging a point or bending a segment of an automation lane is already heard live and is one
  undo step. Clip envelopes (audio Volume and Pan, MIDI Velocity and Volume) reach the sound
  only when the mouse is released.
- Automation and clip-envelope segments can already be bent. The stages of an audio clip's ADSR
  are straight lines. The ADSR is edited on the Arrangement clip and in the clip editor's ADSR
  tab.
- On an Arrangement clip, Alt-drag over the body of a clip with its own loop slides the content
  inside the clip, and a double-click opens the clip editor.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Move a selected range of automation (Priority: P1)

I select part of an automation lane and drag it up or down. That part moves as a whole; what
comes before and after stays exactly as it was.

**Why this priority**: the report calls it "the basics; every producer uses it". Today it takes
adding points by hand and moving each one.

**Independent Test**: draw a filter sweep, Shift-drag over its middle, drag the selection up,
and compare the lane before and after inside and outside the range.

**Acceptance Scenarios**:

1. **Given** a selected range, **When** I drag inside it up or down, **Then** every value in the range shifts by the same amount, a pair of points appears at each edge, and values outside the range do not change.
2. **Given** a drag in progress, **When** I look at the lane, **Then** the moved part is orange, its old position stays as a dashed line, and a read-out shows the shift.
3. **Given** the transport is playing inside the range, **When** I drag, **Then** the parameter follows live.
4. **Given** a drag, **When** its highest or lowest value reaches the limit of the parameter, **Then** the whole range stops there and keeps its shape.
5. **Given** a finished drag, **When** I undo once, **Then** the lane is as it was before the drag.
6. **Given** a drag in progress, **When** I press Esc, **Then** the lane returns to its state before the drag, with no added points and no undo step.
7. **Given** a range I have just moved, **When** I drag it again, **Then** it moves again without piling up more points at the edges.

---

### User Story 2 - Hear a clip envelope while dragging it (Priority: P2)

With a loop playing, I drag a point of a clip's volume envelope and hear the level change as I
move, so I can stop when it sounds right.

**Why this priority**: tuning by ear is impossible when the result is heard only after release.
It changes no gesture anyone has learned.

**Independent Test**: loop an audio clip, hold a volume point and drag it down without
releasing; the level drops on the part of the loop the edit covers.

**Acceptance Scenarios**:

1. **Given** a playing audio clip, **When** I drag a Volume or Pan point, **Then** I hear the change before I release.
2. **Given** a playing MIDI clip, **When** I drag a Volume point, **Then** I hear it before I release; **When** I drag a Velocity point, **Then** notes that start after the change use it.
3. **Given** a playing clip, **When** I bend a segment or draw with the Line tool, **Then** it is heard live in the same way.
4. **Given** a drag in the audio clip editor or over a MIDI clip's envelope, **When** it is in progress, **Then** the point's value is shown next to it.
5. **Given** a drag of any length, **When** I release and undo once, **Then** the envelope is as it was before the press.
6. **Given** a drag in progress, **When** I press Esc, **Then** the picture and the sound return to the state before the press and no undo step is added.
7. **Given** a playing loop, **When** I drag for several passes, **Then** playback never stops, restarts or drops out.

---

### User Story 3 - Bend the ADSR stages of an audio clip (Priority: P3)

I want a fade-in that swells instead of rising in a straight line, so I Alt-drag the attack line
of the clip and bend it.

**Why this priority**: it adds a new sound shape rather than removing a daily obstacle, and it
is the only part that changes what a project stores.

**Independent Test**: give a clip a long release, Alt-drag its line on the Arrangement clip,
save, reopen and export; the drawn curve, playback and export agree.

**Acceptance Scenarios**:

1. **Given** an audio clip with an attack, decay or release, **When** I Alt-drag that stage's line in the ADSR tab or on the Arrangement clip, **Then** the line bends so that its middle follows the pointer, and the read-out names the stage and its amount.
2. **Given** a bent stage, **When** I double-click its line or its Curve value, **Then** it becomes straight again.
3. **Given** the ADSR tab, **When** I look at the panel, **Then** Attack, Decay and Release each show a Curve value from −100 % to +100 %, which I can drag or type.
4. **Given** an edit in either place, **When** I look at the other, **Then** it shows the same shape.
5. **Given** a bent stage, **When** I save and reopen the project, **Then** the shape is the same.
6. **Given** a project saved before this feature, **When** I open it, **Then** every stage is straight and the clip sounds as before.
7. **Given** a clip with a loop of its own, **When** I Alt-drag its body away from an ADSR line, **Then** its content slides, as today.
8. **Given** a straight stage or any other part of the clip, **When** I double-click, **Then** the clip editor opens, as today.

### Edge Cases

**Range move**

- *Empty lane*: the range takes the parameter's current value and moves from there; outside, the lane holds the current value.
- *Stepped parameter* (a switch, a bank): the shift goes level by level, and the read-out names it in levels.
- *Range already at the limit*: dragging further does nothing and adds no undo step.
- *Drag back to the start*: the lane is unchanged, with no added points and no undo step.
- *Press without moving*: clears the selection and moves the playhead when stopped, as a click does today.
- *Range edge on an existing point*: the values on both sides are kept; only the missing point of the pair is added.
- *Range edge inside a bent segment*: both halves keep their drawn shape.
- *Tempo lane*: works like any lane; the time axis settles on release, as it does for a point drag.

**Live envelopes**

- *Transport stopped*: the edit is applied the same way and heard on the next start.
- *Part already played*: not heard until playback reaches it again.
- *Clip deleted, moved or changed by undo or MCP during the drag*: the gesture ends and nothing is written to another clip.
- *Window loses the mouse during a drag*: treated as a cancel, like Esc.

**ADSR curves**

- *Stage of zero length*: there is no line to bend; its Curve value is unavailable and reads 0 %.
- *Handle double-click*: resets the stage as today, and its curve with it. The panel's Reset straightens all three.
- *Split*: the attack and decay curves stay with the left piece and the release curve with the right. Stages created by the split fade are straight.
- *Clip shortened below its stages*: the stages shrink to fit as today and keep their curves.
- *Sustain at 100 %*: the decay is flat, so bending it changes nothing visible; the line cannot be grabbed for a bend.
- *Linked clips*: selected linked audio clips take the same curve in the same undo step, as for the handles.
- *Line under a handle*: the handle wins.
- *Alt-click without a drag*: keeps today's meaning (pick a clip alone, type a handle's value).

## Requirements *(mandatory)*

### Functional Requirements

**Range move (#264)**

- **FR-001**: Users MUST be able to drag vertically from anywhere inside a selected automation range to shift all its values by one amount. This includes a press on a point inside the range. Point removal, bending with Alt and the right-click menu keep their current gestures there.
- **FR-002**: The move MUST leave every value outside the range unchanged, including the shape of a bent segment cut by the range edge.
- **FR-003**: The move MUST stop as a whole when any value in it reaches the parameter's limit.
- **FR-004**: Holding Shift during the drag MUST give fine movement, at the same ratio as a point drag. Pressing or releasing Shift mid-drag MUST NOT make the range jump.
- **FR-005**: The range MUST stay selected after the move, and moving it again MUST NOT add further points at its edges.
- **FR-006**: The move MUST work on every lane that supports range selection: tracks, groups, returns and the master.
- **FR-007**: The pointer MUST show an up-down cursor over a selected range, and the read-out MUST show the signed shift: in percent of the parameter's range, or in levels for a stepped parameter.

**Live envelopes (#117)**

- **FR-008**: Moving a point, bending a segment and drawing with the Line tool MUST be heard during the gesture, for audio-clip Volume and Pan and MIDI-clip Velocity and Volume, in Arrangement clips and in Session slots where the editor offers that envelope.
- **FR-009**: The envelope heard MUST always be a complete, valid state of the envelope on screen; a half-updated envelope MUST never be played.
- **FR-010**: Live updates MUST NOT stop, restart or interrupt playback, and MUST NOT add clicks that a slow, manual change of the same size would not have.
- **FR-011**: The value of the dragged point MUST be shown next to it, in the unit of the envelope.
- **FR-012**: The existing ways to add, move and remove envelope points MUST keep working unchanged.

**ADSR curves (#319)**

- **FR-013**: Attack, decay and release of an audio clip MUST each have a curve amount from −100 % to +100 %, where 0 % is a straight line. The amount MUST bend a stage with the same curve family as automation segments.
- **FR-014**: Alt-drag on a stage's line MUST bend it, in the ADSR tab and on the Arrangement clip. Double-click on a bent line MUST make it straight.
- **FR-015**: On an Arrangement clip, the bend MUST apply only on the line itself. Everywhere else on the clip, Alt-drag and double-click MUST do what they do today.
- **FR-016**: The ADSR panel MUST show a Curve value for the three stages that follows Nota's value-control rules: drag, fine drag, double-click for 0 %, typed value.
- **FR-017**: The drawn line, the shaped waveform, playback, freeze and export MUST all use the same shape.
- **FR-018**: Curve amounts MUST be saved with the project and carried by every operation that copies the ADSR: copy, duplicate, paste, split, moving between Arrangement and Session, and stem separation.
- **FR-019**: Projects without curve amounts MUST open with straight stages and sound unchanged.

**All three**

- **FR-020**: Each gesture MUST be exactly one undo step, and a gesture that ends where it began MUST add none.
- **FR-021**: Esc or losing the mouse during a gesture MUST restore the picture and the sound to the state before the press, without an undo step.
- **FR-022**: The new gestures MUST be listed in Preferences → Shortcuts with the other mouse gestures.

### Key Entities

- **Automation range**: one lane and a start and end time, with the lane's points in between. Moving it changes values, never times.
- **Clip envelope**: the points of one clip parameter, each with a time, a value and the bend of the segment after it. Its stored form does not change.
- **Clip ADSR**: attack, decay and release times and a sustain level; now also one curve amount for each of the three timed stages.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Raising the middle of an existing automation shape takes two gestures (select, drag) instead of adding and moving points one by one.
- **SC-002**: After any range move, sampled values outside the range differ from the original by no more than 0.1 % of the parameter's range, and values inside differ from the original plus the shift by no more than 0.1 %.
- **SC-003**: While dragging an envelope point over a playing clip, a change is audible within 100 ms of the pointer moving, when the playhead is in the affected part.
- **SC-004**: Dragging an envelope point continuously for 30 seconds over a playing loop causes no dropouts in a project that plays without dropouts otherwise.
- **SC-005**: One undo reverts any gesture in this feature, whatever its length; Esc leaves the project identical to its state before the press.
- **SC-006**: For a clip with bent stages, exported audio matches the shape drawn on screen to within 0.1 dB wherever the shape is above −60 dB.
- **SC-007**: Existing projects with clip ADSRs export identically before and after this feature.

## Assumptions

- The mockup is the agreed look; this spec adds the behaviour it cannot show. Where they differ, this spec wins and the mockup is updated.
- One deliberate difference from the mockup: a double-click resets only a stage that is bent. On a straight stage of an Arrangement clip it opens the editor, as today.
- The Curve column in the ADSR panel is not in #319. It was added in the mockup so the amount is always visible and can be typed.
- Bending is Alt-drag for the ADSR, as #319 asks, although clip-envelope segments bend with a plain drag. On an Arrangement clip a plain drag has to keep moving the clip.
- The Erase tool keeps applying on release.

**Out of scope**

- From #117: a Settings option for the point-removal gesture, and deleting selected points from the keyboard. The first was not in the agreed mockup; the second needs point selection, which is #116. The pull request therefore references #117 without closing it, unless those two are moved to another issue.
- Selecting and transforming several envelope points (#116).
- Moving an automation range in time, scaling or tilting it.
- ADSR curves for MIDI clips, instruments and modulators, and MCP tools for the clip ADSR (none exist today).

**Dependencies**

- None on open work. #636 (`specs/142-stable-automation-lanes`) changes how lanes are addressed, not their points, so either can land first.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
