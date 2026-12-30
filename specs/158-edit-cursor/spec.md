# Feature Specification: Edit cursor during playback

**Feature Branch**: `feat/1560-edit-cursor`

**Created**: 2026-12-29

**Status**: Draft

**Input**: Issue [nota-daw/nota#1560](https://github.com/nota-daw/nota/issues/1560): while the song plays, the edit position is the moving playhead, so cutting and pasting in the Arrangement hardly works. Add a second, stationary cursor for edits.

**Mockup**: [`mockup.html`](mockup.html) — the edit cursor in every state, live. Agreed on 2026-12-29: the cursor stays when playback stops, and placing it pauses Follow.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cut and paste while the song plays (Priority: P1)

A producer listens to the chorus and wants to cut the bass line at bar 7. They click the bass clip at bar 7. A white line appears there, the music carries on, and Split cuts the clip exactly at that line. They click an empty place on another track and paste there.

**Why this priority**: This is the request. Without it, edits land wherever the playhead happens to be.

**Independent Test**: Start playback, click a clip, split, click a lane, paste. Compare the edit positions with the clicked grid lines and listen for a jump in playback.

**Acceptance Scenarios**:

1. **Given** the song is playing, **When** the user clicks a lane or a clip, **Then** the edit cursor appears at the nearest grid position and playback carries on without a jump.
2. **Given** an edit cursor inside a selected clip, **When** the user splits, **Then** the clip is cut at the edit cursor, wherever the playhead is.
3. **Given** a copied clip and an edit cursor, **When** the user pastes, **Then** the clip starts at the edit cursor, on the track they last clicked.
4. **Given** an edit cursor, **When** the user clicks another place on a lane, **Then** the cursor moves there. There is never more than one.
5. **Given** an edit cursor, **When** the user clicks the ruler, **Then** playback moves there and the edit cursor stays.
6. **Given** the song is playing with no edit cursor, **When** the user splits or pastes, **Then** the edit lands at the playhead, as today.

---

### User Story 2 - Keep the place in view (Priority: P2)

With Follow on, the view scrolls after the playhead. The producer clicks a clip to edit it, and the view stops scrolling so the clip stays on screen. When done, they press P and the view goes back to the playhead.

**Why this priority**: Story 1 works without it, but with Follow on the place being edited soon leaves the screen.

**Independent Test**: Turn Follow on, play, click a lane, and let the playhead run past the edge of the view. Then press P.

**Acceptance Scenarios**:

1. **Given** the song is playing with Follow on, **When** the user places or moves the edit cursor, **Then** Follow pauses and the view stays where it is.
2. **Given** Follow is paused this way, **When** the user chooses Show playhead (P), **Then** the playhead comes into view, Follow resumes and the edit cursor stays.
3. **Given** Follow is off, **When** the user places the edit cursor, **Then** Follow stays off.
4. **Given** the edit cursor is outside the visible part, **When** the user looks at the ruler, **Then** an arrow at that end shows its direction, and a click on the arrow brings it into view without moving it or the playhead.

---

### User Story 3 - Keep the place after stopping (Priority: P2)

The producer stops the song. The playhead returns to where playback started, and the edit cursor stays, so the next cut or paste still lands in the chosen place.

**Why this priority**: Without it, stopping silently moves the edit position.

**Independent Test**: Place the cursor, stop, paste, then click a lane and paste again.

**Acceptance Scenarios**:

1. **Given** an edit cursor, **When** playback stops or pauses, **Then** the playhead behaves as today and the edit cursor stays.
2. **Given** playback is stopped with an edit cursor, **When** the user splits or pastes, **Then** the edit lands at the edit cursor.
3. **Given** playback is stopped with an edit cursor, **When** the user clicks a lane or a clip, **Then** the playhead moves there, as today, and the edit cursor goes.
4. **Given** playback is stopped with an edit cursor, **When** the user starts playback, **Then** it starts from the playhead and the edit cursor stays.
5. **Given** an edit cursor, playing or stopped, **When** the user presses Esc, **Then** the cursor and the selection are cleared, and edits use the playhead again.

### Edge Cases

- **Time selection**: Split still cuts at the edges of the selection, whether or not there is an edit cursor. Making a selection leaves the cursor where it is.
- **Selecting several clips**: Ctrl-click, Shift-click, a marquee, and dragging, resizing or right-clicking a clip do not place or move the cursor.
- **Right-click commands**: Split here and Paste in the menu of a lane or clip keep using the clicked place.
- **Automation lanes**: a plain click on an empty place in an automation lane, those of returns and Master included, counts as a click on a lane. Editing a point does not.
- **Clip fully past the cursor**: if no selected clip lies across the cursor, Split changes nothing and says so.
- **Cursor and playhead in the same place**: both can be told apart; the cursor's flag is at the foot of the ruler, the playhead's at the top.
- **Loop**: when playback wraps, the cursor stays.
- **Recording**: while recording, a click places the cursor as in playback and does not disturb the take. During the count-in, a click behaves as today.
- **Esc during a drag**: the first press only cancels the drag, as today.
- **Undo and redo**: they do not move, remove or restore the cursor.
- **Edits that move content**: inserting silence or moving a section leaves the cursor at the same bar and beat.
- **Opening or creating a project**: there is no edit cursor.
- **Leaving the Arrangement**: the cursor is still there on return.

## Requirements *(mandatory)*

### Functional Requirements

**Placing**

- **FR-001**: During playback, a plain click on a lane or a clip in the Arrangement MUST place the edit cursor at that position, snapped as a click that moves the playhead is today. What the click selects MUST stay as today.
- **FR-002**: Placing, moving or removing the cursor MUST NOT move the playhead or interrupt playback or recording.
- **FR-003**: There MUST be at most one edit cursor, and only a plain lane or clip click during playback MUST place or move it.
- **FR-004**: The cursor MUST stay when playback stops, pauses, loops, is moved or starts again.
- **FR-005**: While stopped, a plain click on a lane or a clip MUST move the playhead as today and remove the cursor.
- **FR-006**: Esc MUST remove the cursor together with the selection in one press, after any drag in progress has been cancelled.

**Editing**

- **FR-007**: While there is an edit cursor, playing or stopped, these commands MUST use it instead of the playhead, from the keyboard, the Edit menu and the command palette alike: Split, Paste of clips, Paste of a clip copied in Session, Paste of automation, Paste bounced audio, and the commands that act on the section at the playhead (reset name, move earlier, move later, duplicate, delete).
- **FR-008**: Without an edit cursor, those commands MUST use the playhead as today.
- **FR-009**: The place where an edit lands MUST be fixed when the command is given, even if the edit takes time to finish.
- **FR-010**: While there is a cursor, command names and status messages that name the playhead as the edit position MUST name the edit cursor instead.

**Seeing**

- **FR-011**: The cursor MUST look as in the mockup: a line in the main text colour, dashed across the lanes and solid on the track a paste lands on, with a flag at the foot of the ruler. It MUST never be orange.
- **FR-012**: The cursor MUST be readable and distinct from the playhead in every built-in colour theme and at every track height.
- **FR-013**: While the cursor is outside the visible part, the ruler MUST show an arrow at that end. A click on it MUST bring the cursor into view. When the playhead's arrow is at the same end, both MUST be visible and clickable.
- **FR-014**: Placing or moving the cursor during playback with Follow on MUST pause Follow in the same way as scrolling by hand does today, and it MUST resume in the same ways.

**Everywhere else**

- **FR-015**: The cursor MUST NOT be saved with the project or be part of undo.
- **FR-016**: The shortcuts list MUST include the click that places the cursor and Esc that removes it.

### Key Entities

- **Edit cursor**: a position in the song where edits land, or nothing. Independent of the playhead. Lives until it is removed or the project is closed.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: During playback, 100% of checked cuts and pastes land exactly on the clicked grid position, wherever the playhead is.
- **SC-002**: Cutting a clip at a chosen place during playback takes one click and one command.
- **SC-003**: Placing the cursor 100 times during playback causes no audible jump or dropout.
- **SC-004**: The cursor appears within 100 ms of the click in a project with 100 tracks.
- **SC-005**: With Follow on, the edited place is still on screen after a minute of playback, unless the user scrolls or resumes Follow.
- **SC-006**: Users who never click a lane during playback see no change in any command.

## Assumptions

- Alt has no special meaning for placing the cursor; it snaps to the grid as a click does today.
- Dragging the cursor is not part of this change; a new click moves it.
- Stop, Play, Pause and where the playhead returns to do not change.
- Out of scope, still at the playhead: adding a time signature marker, generating audio, writing a device's pattern as a clip, and copying clips from Session to the Arrangement with one command.
- Out of scope: an edit cursor in the piano roll, the audio clip editor and Session, and access from Nota Remote, controllers or MCP.
- Out of scope, tracked in [nota-daw/nota#666](https://github.com/nota-daw/nota/issues/666): what a click does to the playhead while stopped, and a play start marker.
