<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Feature Specification: Advanced envelope editing

**Feature Branch**: `feat/116-advanced-envelope-editing`

**Created**: 2026-12-23

**Status**: Draft

**Mockup**: [`mockup.html`](mockup.html) — the audio clip editor with every state of the feature, live, in both Studio themes (agreed 2026-12-23)

**Input**: Issue [#116](https://github.com/nota-daw/nota/issues/116), milestone 0.63.2: select many
points or a stretch of time in a clip envelope, transform them together, copy and paste them,
insert shapes, thin out dense envelopes, set exact values, and reset Volume and Pan on their own.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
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

**Where things stand today** *(with specs/145, on which this builds)*:

- An audio clip has a Volume and a Pan envelope, a MIDI clip a Velocity and a Volume envelope.
  All four are edited one point or one segment at a time. There is no selection.
- A press on empty space adds a point and keeps hold of it. A plain drag on a line bends it. A
  double-click or right-click removes a point or straightens a line. In the audio editor the
  Line, Erase and Split tools act on the envelope; in a MIDI clip every tool does the same.
- A drag is heard while it lasts, is one undo step, and Esc cancels it.
- An envelope with no points plays at its default: 0 dB for Volume, centre for Pan, 100 % for
  Velocity. The only way back to it is to remove the points one by one.
- The audio editor's side panel shows Clip, Playback and Warp in Envelope mode.

**Words used here**: *Ctrl* means ⌘ on macOS. A *segment* is the line between two neighbouring
points. A *step* is a segment that holds its value and jumps at the next point.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Select points and move them together (Priority: P1)

I drag a frame around part of a volume envelope and move it as one. The shape stays, and I hear
it while I move.

**Why this priority**: it is the core of the request, and every other story acts on a selection.

**Independent Test**: loop a clip with eight volume points, select four with a frame, drag one of
them, and compare the spacing before and after.

**Acceptance Scenarios**:

1. **Given** the Select tool, **When** I drag across empty space, **Then** the points inside the frame are selected and shown in orange with a light ring; two or more also sit in a dashed frame.
2. **Given** a selection, **When** I Shift-click a point, **Then** it is added; **When** I Ctrl-click a point, **Then** it is added or taken away; **When** I Ctrl-drag a frame, **Then** each point inside is added or taken away.
3. **Given** the envelope has the keyboard focus, **When** I press Ctrl A, **Then** all its points are selected, and no clips or notes are.
4. **Given** selected points, **When** I drag any of them, **Then** all move by the same time and value, a dashed line shows where they were, and a read-out shows the held point's position and value.
5. **Given** a group drag, **When** any point reaches the clip edge or the value limit, **Then** the whole group stops in that direction, keeps its shape, and the read-out says it is at the limit.
6. **Given** a drag, **When** I hold Shift, **Then** it keeps to one direction; **When** I hold Ctrl, **Then** it is fine; **When** I hold Alt, **Then** it leaves the grid.
7. **Given** a selection, **When** I press an arrow key, **Then** it moves by one grid step or a small value step; with Shift by a quarter of that.
8. **Given** a selection, **When** I press Delete, **Then** exactly the selected points go.
9. **Given** a selection, **When** I zoom or scroll, **Then** it stays; **When** I press Esc or click empty space, **Then** it clears and no point is added.
10. **Given** nothing is selected, **When** I click empty space, **Then** a point is added, as today.

---

### User Story 2 - Reset one envelope (Priority: P1)

My pan moves are a mess but the volume is right. I reset the pan and the volume stays.

**Why this priority**: it is the second core request, small, and useful without a selection.

**Independent Test**: draw both envelopes, choose Reset pan envelope, check that Pan is empty and
centred and Volume is identical, then undo.

**Acceptance Scenarios**:

1. **Given** Envelope mode, **When** I open Reset beside the envelope picker, **Then** I see one entry for each of the clip's two envelopes, with the value it goes back to, and a separate Reset all envelopes.
2. **Given** both envelopes have points, **When** I reset one, **Then** all its points go, it plays at its default, and the other is unchanged.
3. **Given** an envelope without points, **When** I open the menu, **Then** its entry is unavailable.
4. **Given** any reset, **When** I undo once, **Then** everything it removed is back. No reset asks for confirmation.
5. **Given** an empty envelope, **When** I look at it, **Then** a faint line sits at the default and one line of text says what plays.

---

### User Story 3 - Stretch, scale and tilt (Priority: P2)

I select a fade that is too short and pull its right side until it ends on the bar.

**Why this priority**: moving alone does not fit a shape to new timing or level.

**Independent Test**: select four points, drag each handle of the frame in turn, and check that
the opposite side stays put.

**Acceptance Scenarios**:

1. **Given** two or more selected points, **When** I drag the left or right handle, **Then** time stretches from the opposite side, which is marked as the anchor.
2. **Given** the same, **When** I drag the top or bottom handle, **Then** values scale from the opposite side.
3. **Given** the same, **When** I drag a top corner, **Then** the group tilts: the far side stays and the near side moves most.
4. **Given** the Transform section, **When** I set Time, Tilt or Values, **Then** the change is made around the chosen anchor: First, Centre, Last or a position I set for time; Low, Middle or High for values, and Centre too for Pan.
5. **Given** Volume, **When** I scale values from the panel or the frame, **Then** it is done in dB or linearly, as Scale in says.
6. **Given** a selection, **When** I choose Reverse time, **Then** it is mirrored between its first and last point, bends included; twice gives the original back.
7. **Given** a selection, **When** I choose Flip values, **Then** it is mirrored between its lowest and highest value, or around the centre for Pan. The audio's polarity is not touched.

---

### User Story 4 - Work on a stretch of time (Priority: P2)

I Shift-drag over two beats and pull that part down. The rest of the line does not move.

**Why this priority**: it matches what automation lanes do since specs/145, and it is the way to
edit a part of a line that has no points of its own.

**Independent Test**: Shift-drag over a slope with no points, drag it down, and compare the line
outside the range.

**Acceptance Scenarios**:

1. **Given** the Select tool, **When** I Shift-drag across empty space, **Then** that time is selected over the full height and the points in it are selected.
2. **Given** a time range, **When** I drag inside it up or down, **Then** the line inside moves and the line outside keeps its shape; pairs of points are added at the edges when needed, and moving again adds no more.
3. **Given** a time range, **When** I choose Reset range, **Then** the envelope holds its default inside and is unchanged outside.
4. **Given** a time range, **When** I copy it, **Then** the line at its edges is copied too, even where there is no point.

---

### User Story 5 - Copy, paste and duplicate (Priority: P2)

I copy a pumping shape from one bar and paste it into the next, then into another clip.

**Why this priority**: repeating a shape is common, and today it means redrawing it.

**Independent Test**: copy four points, paste at a later position and in another clip, and compare
spacing, values and bends.

**Acceptance Scenarios**:

1. **Given** selected points or a time range, **When** I copy and paste, **Then** spacing, values and bends are kept and the pasted points are selected.
2. **Given** a paste over existing points, **When** I use Paste, **Then** it replaces the points in the time it covers and the line outside is unchanged; **When** I use Paste between points, **Then** both sets stay. The status line says how many points were pasted and replaced.
3. **Given** a paste, **When** a time range is selected, **Then** it starts there; **When** I chose it from the right-click menu, **Then** it starts at the pointer; otherwise it starts at the playhead, or at the clip's start when the playhead is outside the clip.
4. **Given** points copied from another kind of envelope, **When** I paste them, **Then** they keep their height on the scale and the status line says they were converted.
5. **Given** a selection, **When** I press Ctrl D, **Then** a copy lands one grid step after it; a time range is repeated right after itself.
6. **Given** the envelope has the keyboard focus, **When** I use these keys, **Then** they act on points and never on clips or notes.

---

### User Story 6 - Read and set exact values (Priority: P2)

I select three points and type −6 so all three sit at −6 dB.

**Why this priority**: precision is a stated need, and dragging cannot match numbers.

**Independent Test**: select one, then several points; read, drag and type both fields.

**Acceptance Scenarios**:

1. **Given** one selected point, **When** I look at the Points section, **Then** it shows the point's position and value in the envelope's unit; for several it shows the lowest and highest.
2. **Given** several selected points, **When** I type a value, **Then** all take it; **When** I type a number after a plus (+2 or +−2), **Then** all shift by it.
3. **Given** several selected points, **When** I type a position, **Then** the first point goes there and the rest keep their distance.
4. **Given** the Points section, **When** I choose Straight, Curve or Step, **Then** every segment between selected neighbours takes it; with one point selected, the segment after it does.
5. **Given** segments with different bends, **When** I look at Curve, **Then** it says Mixed; **When** I drag it, **Then** each bend shifts by the same amount; **When** I type it, **Then** all take it.
6. **Given** several selected segments, **When** I drag one of their lines, **Then** all of them bend.

---

### User Story 7 - Insert a shape (Priority: P3)

I select a bar and drop in four triangles instead of drawing sixteen points.

**Why this priority**: useful, but everything it does can be done by hand.

**Independent Test**: insert each shape into a range, with both modes, and compare with the preview.

**Acceptance Scenarios**:

1. **Given** the Shapes section, **When** I pick Ramp, Sine, Triangle, Square or ADSR, **Then** the result is drawn over the envelope before anything changes. It fills the time range, else the span of the selection, else the whole clip, and the section says which.
2. **Given** a preview, **When** I change Repeats, Low or High, **Then** it follows.
3. **Given** Replace, **When** I insert, **Then** the points there go; **Given** Combine, **Then** a Volume or Velocity shape multiplies the envelope and a Pan shape is added to it.
4. **Given** a preview, **When** I press Esc or leave the section, **Then** it goes and nothing has changed.

---

### User Story 8 - Clean up a dense envelope (Priority: P3)

A recorded pan ride left two hundred points. I smooth and thin it until it is easy to edit.

**Why this priority**: it only matters for dense envelopes.

**Independent Test**: raise Simplify on an envelope with 200 points and check the preview, the
count, the ends and the protected points.

**Acceptance Scenarios**:

1. **Given** the Clean up section, **When** I raise Smooth or Simplify, **Then** the new line is drawn over the old one and the section shows the count before and after. The envelope changes only on Apply.
2. **Given** Leave selected points alone is on, **When** I apply, **Then** the whole envelope is treated and the selected points stay exactly as they are. **Given** it is off and points are selected, **Then** only those are treated.
3. **Given** any amount, **When** I apply, **Then** the first and the last point stay.

### Edge Cases

**Selection and movement**

- *Moving past points that are not selected*: the moved points pass over them and the others stay. No point is removed or merged, even on the same time.
- *One point is already at the limit*: the group cannot move further that way, but still moves in the other direction.
- *Points outside the clip after it was shortened*: they are not shown and never selected, by Ctrl A either.
- *Points with the same time or value*: the frame keeps a minimum size, so its handles can be reached. A handle with nothing to scale does nothing and adds no undo step.
- *Frame narrower than its handles*: a point wins over a handle, and a handle over a line.
- *Undo, MCP or another editor changes the envelope*: points that are gone leave the selection; a drag in progress ends, as in specs/145.
- *Switching envelope, mode or clip*: the selection, the range and any preview are cleared. Copied points stay.
- *Several clips open in the MIDI editor*: only the active clip's envelope is edited.

**Values**

- *Scaling silence in dB*: a point at −∞ dB stays there. Other points stop at the limits as a group.
- *A typed value or position outside the range*: a value is held to the limit; a position moves the group as far as it can go.
- *A plus in Curve*: a typed bend is always the bend itself (+30 is a bend of +30 %), because a bend is shown with its sign.
- *A step*: the point that holds its value is counted and selected with the others. Two points a jump apart have no line to set.
- *A flat segment*: Curve is stored but changes nothing visible, as today.
- *Choosing Step for a segment that is a step already*: nothing changes.

**Clipboard**

- *Paste runs past the clip end*: the points past the end are left out, the line ends at the value it would have there, and the status line says how many were left out.
- *One copied point, or several on one time*: they cover no time, so a paste replaces nothing and adds them as a click would.
- *A stretch of time was copied*: after a replacing paste or a duplicate that time is selected, so it can be repeated or moved on.
- *Cut on a time range*: the range goes back to the envelope's default, as with Reset range.
- *Duplicate has no room*: nothing changes, and the status line says why.
- *Nothing copied*: both paste entries are unavailable.
- *The last copy was clips or notes*: the envelope pastes its own last copy. The other clipboards are not touched.

**Panel**

- *Panel too short for a section*: its rows move behind More…, as other sections do today.
- *Clean up with fewer than three points*, *Transform with fewer than two*: shown as unavailable.

## Requirements *(mandatory)*

### Functional Requirements

**Where it applies**

- **FR-001**: Everything here MUST work on audio-clip Volume and Pan and on MIDI-clip Velocity and Volume, wherever the clip editor offers that envelope.
- **FR-002**: The gestures MUST belong to the Select tool. The Draw tool MUST keep today's press-and-drag that adds a point and moves it. Line, Erase and Split MUST keep working as today in the audio editor. Over a MIDI clip's envelope, Draw MUST work the same way and every other tool MUST act as Select.
- **FR-003**: A click on empty space MUST add a point when nothing is selected. A plain drag on a line MUST bend it, and a double-click MUST remove a point or straighten a line, as today.

**Selection**

- **FR-004**: Users MUST be able to select by click, Shift-click, Ctrl-click, frame, Ctrl-frame and time range, and to select all, invert and clear the selection.
- **FR-005**: The selected points, the time range and the envelope being edited MUST each be recognisable without relying on colour alone.
- **FR-006**: The status line MUST show the number of selected points and the time they span, or the start and end of the range.
- **FR-007**: The selection MUST NOT be saved with the project and MUST NOT create undo steps.

**Transforming**

- **FR-008**: Users MUST be able to move, stretch, scale, tilt, reverse and flip a selection, from the canvas or the panel as the mockup shows.
- **FR-009**: Any transformation that would take a point past the clip's edges or the value range MUST be limited as a whole, so the group's shape is kept. Time and value MUST be limited separately when moving. The read-out MUST say when the limit is reached.
- **FR-010**: A transformation MUST NOT remove, merge or add points, except the edge points of a time range and the points that make a step.
- **FR-011**: The anchor and the line's old position MUST be visible during a transformation.
- **FR-012**: Volume MUST scale in dB by default, with a linear choice. Pan and Velocity MUST scale linearly.
- **FR-013**: With a time range selected, any change of values MUST leave the line outside the range unchanged. Stretching time MUST be unavailable for a range.
- **FR-014**: Dragged times MUST land on the editor's snap grid, and Alt or fine movement MUST leave it. A group MUST snap by the held point or edge, so its inner spacing is kept.
- **FR-015**: Straight, Curve and Step MUST be available for one or many segments, and bends MUST be kept by moving, copying and stretching.

**Clipboard, shapes and clean up**

- **FR-016**: Users MUST be able to cut, copy, paste, paste between points, duplicate and delete, as in User Story 5, including between clips.
- **FR-017**: Paste MUST replace by default. The line outside the pasted time MUST be unchanged by a replacing paste, a replacing shape and Reset range.
- **FR-018**: Shapes and Clean up MUST show a preview that is not heard and changes nothing until Insert or Apply.
- **FR-019**: Simplify MUST NOT move the line by more than the tolerance it is set to.

**Reset**

- **FR-020**: Each envelope MUST have its own reset; Reset all envelopes and Reset range MUST be separate commands, and none of them the same as deleting points.
- **FR-021**: A reset envelope MUST have no points and sound exactly like one that was never edited.

**Values**

- **FR-022**: Position, Value, Curve and the Transform, Shapes and Clean up amounts MUST follow Nota's value-control rules: drag, fine drag, typed entry. Time, Tilt and Values MUST read 100 %, 0 % and 100 % again after each change.
- **FR-023**: Position MUST be shown in the same terms as the editor's ruler: bars, or time when the ruler shows time.

**Commands and feedback**

- **FR-024**: Right-click on empty space, a time range, or a point of a selection of two or more MUST open the menu in the mockup. Right-click on any other point MUST delete it, and on a line that is not part of a selection MUST straighten it, as today.
- **FR-025**: Selection, clipboard, transform and reset commands MUST be in the command palette while an envelope is being edited. Keys MUST follow the user's own bindings. New keys and all new gestures MUST be listed in Preferences → Shortcuts.
- **FR-026**: Keys MUST act on the envelope only while it has the keyboard focus. Then they MUST NOT reach clips, notes or tracks.
- **FR-027**: Every move, transformation and bend by dragging, on the canvas or in the panel, MUST be heard while it lasts, under the rules of specs/145 (FR-009, FR-010).
- **FR-028**: Every command and every drag MUST be exactly one undo step, or none when nothing changed. Esc MUST cancel in this order: a drag, a menu, a preview, the selection.
- **FR-029**: An edit MUST NOT change the clip's other envelope or any other clip setting.
- **FR-030**: The side panel MUST show Points, Transform, Shapes and Clean up in Envelope mode, above the sections it has today, which all stay.

### Key Entities

- **Envelope point**: a time, a value and the bend of the segment after it. Its stored form does not change.
- **Selection**: a set of points of the envelope being edited. Lasts while that envelope is open.
- **Time range**: a start and an end time in one envelope. Exclusive with a free selection of points.
- **Copied points**: points with their spacing, their length in time and the kind of envelope they came from. Lasts until the next envelope copy or until Nota closes.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Moving any number of points together takes two gestures: select, drag.
- **SC-002**: Resetting one envelope takes two clicks, and the other envelope is identical before and after.
- **SC-003**: After any move, spacing and value differences within the group differ from the original by no more than 0.1 % of the range, at the limits too.
- **SC-004**: After a range move, a range reset, a replacing paste or a replacing shape, sampled values outside the affected time differ from the original by no more than 0.1 % of the range.
- **SC-005**: With 1,000 points selected, a drag follows the pointer without visible lag, and a change is audible within 100 ms when the playhead is in the affected part.
- **SC-006**: Dragging a group for 30 seconds over a playing loop causes no dropouts in a project that plays without them otherwise.
- **SC-007**: One undo reverts any single edit in this feature; Esc during a drag leaves the project identical to before the press.
- **SC-008**: An envelope edited with every command here is identical after saving and reopening the project, and older projects open and sound unchanged.

## Assumptions

- The mockup is the agreed look; this spec adds what it cannot show. Where they differ, this spec wins and the mockup is updated.
- The mockup shows an audio clip. In a MIDI clip the envelope picker stays where it is, on the canvas, and Reset sits beside it.
- MIDI over the envelope: letting Draw add and drag a point there is new to this spec. Without it, a MIDI clip would lose press-and-drag, since Select now draws a frame.
- Differences from the mockup: stretching time is unavailable for a time range (FR-013), typed entry works in every field, and paste without a target starts at the playhead.
- A step is stored as two points at practically the same time, as the Line tool's Steps are now. The project format and the engine's envelopes therefore do not change.
- Nota's envelopes have no required end points: the line holds its first and last value to the clip's edges. Nothing needs protecting on delete.
- Changing a clip's time by stretching it scales its envelopes as today.

**Out of scope**

- From #116: drawing freehand, snapping to nearby points and transients, and skewing in time (tilt covers values). They were not in the agreed mockup. Whether #116 is closed with these left out is decided when the pull request is opened.
- From #117: a setting for the point-removal gesture. Deleting selected points from the keyboard, the other part left from specs/145, is covered here.
- Automation lanes, controller lanes and note expression, which have their own selection.
- MCP tools for the new commands.

**Dependencies**

- specs/145 ([nota-daw/nota#1435](https://github.com/nota-daw/nota/pull/1435)), not merged yet. This branch is stacked on it, and it has to land first.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
