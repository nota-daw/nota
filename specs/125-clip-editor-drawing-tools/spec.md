# Feature Specification: Clip editor drawing tools and a lighter layout

**Feature Branch**: `feat/clip-editor-drawing-tools-1224`

**Created**: 2026-12-08

**Status**: Draft

**Input**: User description: "Clip editor: drawing tools for the piano roll, and a lighter editor layout (nota-daw/nota#1224, approved). Seven edit tools (Select, Draw, Paint, Line, Erase, Split, Mute) that work the same in the note grid, controller lanes and audio envelope, with per-tool options next to the palette and the hint in a status line; one header row; one side panel with a section rail (Clip, Notes, Scale, Display, Generate for MIDI; Clip, Playback, Warp, Display for audio) that never scrolls — sections stack when tall, one at a time below ~420 px; panel on the left by default with a Preferences › Editing setting for the right; a labelled Hear toggle; clearer scale display (in-scale rows lighter, root brightest, keyboard names scale notes, out-of-scale notes hatched); Keep drawn notes in the scale. Every current control keeps a home (mapping table in the issue). Delivered in three steps: layout; Select/Draw/Erase (covers #554); Paint/Line/Split/Mute, chord stamp, keep-in-scale."

Approved issue [#1224](https://github.com/nota-daw/nota/issues/1224). Related: [#554](https://github.com/nota-daw/nota/issues/554) (Draw mode, folded into step 2 here).

## Clarifications

### Session 2026-12-08

- Q: Which keys pick the tools? → A: `1`–`7` in palette order. (The numbers beside the generators in an old mockup were never bound, so nothing else uses digits here.)
- Q: Is the picked tool remembered? → A: For the session, across clips; after a restart the editor starts with Select.
- Q: How are out-of-scale notes marked? → A: Hatch only, no red edge.
- Q: Track mode stacks every clip of the track in its own row of the clip strip, which looks odd with many clips — in scope? → A: Yes (User Story 7): one row per track, a capped strip height, the rest behind a menu.
- Q: Do the tools reach the MPE expression lanes (Bend, Pressure, Slide)? → A: Yes (User Story 8), with the gestures those lanes have today kept.
- Q: Can the curve between two points be bent (community request)? → A: Yes (User Story 9): drag a segment to bend it, in every lane that stores curves; MPE expression stores straight segments, so there the Line tool's Curve shape draws the bend as points.
- Q: Can a second tool be one key away (community request: Select primary, Draw secondary, or the reverse)? → A: Yes — a primary and a secondary tool; holding Tab gives the secondary. A tap of Tab still cycles the detail tabs. Ctrl/⌘ and Alt keep today's meaning, so the earlier "hold Alt for Select" is dropped (Alt already turns snapping off).

### Implementation notes (PR 2)

- Right-click (FR-014): in **Select** a right-click keeps the menus it opens today — the articulation menu on a note (spec 085), Clear in the controller and expression lanes, reset in the velocity lane. In every other tool it deletes the note, point or warp marker under the pointer. The expression lanes keep right-click Clear in every tool (FR-028a).
- Undo names (FR-026): Nota's undo has no step names anywhere, so a gesture is one unnamed undo step; naming steps is left to a change of the undo system.
- Audio fades (PR 3): the engine has no clip fade, so Line from a clip edge writes the fade into the clip's volume envelope (a ramp from silence at the edge). A clip fade of its own would be an engine change outside #1224.
- Split and Mute in the lanes do nothing (they act on notes); in the velocity lane Paint sets each stem like Draw, and Line ramps the stems between the press and the pointer.
- Drag on a curve segment bends it in Select and Draw (FR-028b); Draw elsewhere on the lane still draws. The bend shows a vertical-resize cursor in the controller lanes.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Delivery.** One spec, three pull requests (constitution V — one logical change per PR),
each usable on its own:

1. **Layout** — User Stories 1, 2, 6, 7 and 10: one header row, status line, side panel with the
   section rail and the left/right setting, the Hear toggle, the scale display, the compact
   Track-mode clip strip, and Start, Length and Loop made editable in the Clip section. No new
   note-editing behaviour; today's gestures keep working.
2. **Core tools** — User Stories 3, 8 (Select, Draw, Erase part) and 9: the tool palette with
   Select, Draw and Erase (covers #554), the same three in the MPE expression lanes, and
   segment bending in the lanes.
3. **More tools** — User Stories 4, 5 and 8 (Paint, Line part): Paint, Line, Split, Mute, the
   chord stamp, Keep drawn notes in the scale, Paint and Line in the expression lanes.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A clip editor that fits on one header row (Priority: P1)

A producer opens a MIDI or audio clip and sees the notes or the waveform with one header
row above them: the view switch (Notes / Envelopes, or Sample / Envelope / ADSR), the snap
grid, the scale, Fit, Hear and the side-panel toggle. Everything else — clip position and
length, loop, quantize, transpose, fold, warp, gain, the generators — is in one side panel,
not in a second header row or a third column. The edit hint that used to sit in the header
is in a status line under the editor, next to the selection summary (MIDI) or the file
details (audio).

**Why this priority**: It is the foundation the tools stand on: without it, adding a tool
palette makes a crowded header worse. It also removes today's scrolling and the width the
audio editor gives away.

**Independent Test**: Open a MIDI clip and an audio clip; check the header has one row,
every control listed in the control map (FR-030) is reachable, and the edit hint and
selection summary are in the status line.

**Acceptance Scenarios**:

1. **Given** a MIDI clip is open, **When** the user looks at the editor, **Then** the header has exactly one row and the controls that were on the second row are in the side panel.
2. **Given** an audio clip is open, **When** the user looks at the editor, **Then** Clip, Playback and Warp are side-panel sections and the waveform uses the remaining width.
3. **Given** any clip is open, **When** the user hides the side panel, **Then** the grid or waveform takes the full width, and showing the panel again restores the section that was showing.
4. **Given** the user changed a setting in its new home (for example quantize strength), **When** they use it, **Then** it behaves exactly as before the move.

---

### User Story 2 - A side panel that never scrolls (Priority: P1)

The side panel has a narrow rail of section icons along its outer edge: Clip, Notes,
Scale, Display and Generate for MIDI; Clip, Playback, Warp and Display for audio. When the
editor is tall, the sections are shown one under another. When the editor is short — for
example docked under the arrangement — the panel shows one section at a time, and a click
on the rail switches section. The panel never shows a scroll bar. It sits on the left by
default; Preferences › Editing puts it on the right.

**Why this priority**: The scrolling panel is the reason controls were pushed into the
header and a second column. Fixing it is what lets the header stay one row.

**Independent Test**: Resize the docked editor from its tallest to its shortest height and
check that every section's controls stay reachable with no scroll bar; switch the panel
side in Preferences and check the panel and rail move.

**Acceptance Scenarios**:

1. **Given** the editor is tall enough for all sections, **When** the user opens a clip, **Then** the sections stack and the rail marks the section in focus.
2. **Given** the editor is too short for the sections to stack, **When** the user clicks a rail icon, **Then** only that section shows and all its controls are visible without scrolling.
3. **Given** the editor is tall enough for some sections but not all, **When** the user clicks a rail icon, **Then** that section shows with the sections after it that fit (or before it, when it is last), and none is cut off.
3. **Given** the user picked a section, **When** they select another clip of the same kind, **Then** the same section stays picked.
4. **Given** a new install, **When** the user opens a clip, **Then** the panel is on the left; **When** they choose Right in Preferences › Editing, **Then** the panel and its rail move to the right at once and stay there after a restart.

---

### User Story 3 - Draw and erase notes without double-clicking (Priority: P1)

A composer writing by mouse picks Draw from the tool palette in the header (or by its
key) and places notes with single clicks, dragging to set the length; right-click deletes.
Erase deletes every note it is clicked on or dragged across. Select keeps today's box
select, move and resize. The same tools work in the controller lanes: Draw sets velocity,
bend, pressure, slide and CC values under the pointer; Erase removes the points it crosses.
On the audio envelope Draw adds and moves points.

**Why this priority**: This is the request the community makes most (#554 and #1224):
writing notes by mouse costs one double-click per note today.

**Independent Test**: With Draw picked, enter an eight-note phrase with eight clicks; with
Erase, delete four of them in one drag; undo restores them in one step.

**Acceptance Scenarios**:

1. **Given** Draw is picked, **When** the user clicks an empty grid cell, **Then** one note appears at the snapped position with the tool's length and velocity, and the instrument plays it if Hear is on.
2. **Given** Draw is picked, **When** the user presses and drags right, **Then** the new note's end follows the pointer on the snap grid.
3. **Given** Draw is picked, **When** the user presses on an existing note and drags, **Then** the note moves instead of a new one being drawn.
4. **Given** any tool but Select is picked, **When** the user right-clicks a note or point, **Then** it is deleted (Select keeps its menus, see Implementation notes).
5. **Given** Erase is picked, **When** the user drags across several notes, **Then** every note the pointer touched is deleted, and one undo restores them all.
6. **Given** Draw is picked in the velocity lane, **When** the user drags across several notes' bars, **Then** each bar takes the value under the pointer.
7. **Given** Select is the primary tool and Draw the secondary, **When** the user holds Tab and clicks the grid, **Then** a note is drawn, and releasing Tab returns to Select; **When** they press Esc, **Then** the primary tool is picked again.
8. **Given** a tool is picked, **When** the user looks at the status line, **Then** it shows that tool's gestures.

---

### User Story 4 - Paint runs, draw lines, split and mute (Priority: P2)

A beatmaker picks Paint and drags across the grid to lay a note on every step (repeating
one pitch, or stepping up, down or randomly as the option says); moving the pointer up or
down while painting changes pitch. Line draws notes along a straight line in the grid, and
a straight, curved or stepped ramp in a lane or on the audio envelope (a fade from a clip
edge). Split cuts a note on the grid where it is clicked, or every note under the cut with
Shift; on audio it splits the clip. Mute mutes the notes it is clicked on or dragged
across; doing it again unmutes them.

**Why this priority**: These are the tools that make drawing fast rather than merely
possible; they build on the palette from Story 3.

**Independent Test**: Paint a 16-step hi-hat run in one drag; draw a velocity ramp from 20
to 118 across a bar in one drag; split a held chord at beat 3 with Shift; mute two notes
with one drag.

**Acceptance Scenarios**:

1. **Given** Paint with Step 1/16 and Repeat, **When** the user drags across one bar, **Then** 16 notes of the same pitch appear, one per step.
2. **Given** Line is picked in the velocity lane, **When** the user drags from the first to the last note of a bar, **Then** the velocities follow a straight ramp between the two ends.
3. **Given** Line is picked on an audio clip's envelope, **When** the user drags from the clip's start, **Then** a fade-in ramp is drawn.
4. **Given** Split is picked, **When** the user Shift-clicks across a chord, **Then** every note under the cut is split there.
5. **Given** Mute is picked, **When** the user drags across notes, **Then** those notes are muted (drawn and played as muted) and dragging across them again unmutes them.

---

### User Story 5 - Draw chords and stay in the scale (Priority: P3)

A user who is not a keyboard player sets Draw's Chord option (for example minor triad) and
places a whole chord with one click. With the scale on and **Keep drawn notes in the
scale** on, every note that Draw, Paint and Line place lands on a scale note, so a run or
a line never adds a wrong note.

**Why this priority**: Valuable, but it refines the tools from Stories 3 and 4.

**Independent Test**: With C minor and Keep on, paint an Up run across an octave: every
note is in C minor. Set Chord to a triad and click once: three notes appear.

**Acceptance Scenarios**:

1. **Given** Draw's Chord option is a triad, **When** the user clicks the grid, **Then** the chord's notes are placed together, and one undo removes them all.
2. **Given** the scale is on and Keep drawn notes in the scale is on, **When** the user draws on an out-of-scale row, **Then** the note lands on the nearest scale note.
3. **Given** Keep is on, **When** the user moves an existing out-of-scale note, **Then** it is not forced into the scale (only placing is constrained).

---

### User Story 6 - See the scale and Hear at a glance (Priority: P2)

With the scale on, the rows of the scale's notes are clearly lighter than the others, the
root's rows are the brightest, the keyboard names only scale notes and marks the root,
and notes outside the scale are marked. The Hear button (audition notes while editing) is
a labelled toggle that shows plainly whether it is on.

**Why this priority**: Both were reported as hard to read; they are part of the layout step
and cheap.

**Independent Test**: Turn the scale on and off and compare rows, keyboard and an
out-of-scale note; toggle Hear and check its look and label change.

**Acceptance Scenarios**:

1. **Given** the scale is on, **When** the user looks at the grid, **Then** in-scale rows, out-of-scale rows and root rows are three clearly different shades in every colour theme.
2. **Given** the scale is on and a note lies outside it, **When** the user looks at it, **Then** it is marked as out of scale while keeping its track colour.
3. **Given** Hear is on, **When** the user looks at the header, **Then** the button shows the "on" (picked) look with its label; when off, it shows the plain look.

---

### User Story 7 - Track mode without a tower of clip bars (Priority: P2)

A producer switches the clip editor to Track mode on a track with thirty short clips. Today
the clip strip under the ruler gives a clip that overlaps another a row of its own, and each
shown reference track adds rows too, so the strip can grow into a tall stack that pushes the
notes down. After the change the strip stays one compact band: the track's clips sit side by
side in one row, overlapping clips are layered in that row, and reference tracks beyond the
height cap move behind a menu.

**Why this priority**: Track mode is where many clips meet the editor; the stacked strip eats
the grid's height that this feature is trying to give back.

**Independent Test**: Open Track mode on a track with 30 clips, some overlapping, with three
reference tracks shown; the strip is at most three rows high, every clip can be reached and
picked, and the grid keeps its height.

**Acceptance Scenarios**:

1. **Given** Track mode on a track with 30 clips, two pairs overlapping, **When** the editor opens, **Then** the edited track's clips sit in one row, overlapping clips drawn layered (the later on top, a small count on the overlap), and the strip is one row high.
2. **Given** that strip, **When** the user clicks a layered spot, **Then** the clip on top becomes active; clicking again on the same spot steps to the clip under it.
3. **Given** five reference tracks shown, **When** the strip lays out, **Then** it shows at most three rows (the edited track and two reference tracks) and a "+3" chip that opens a menu listing the other tracks with their eye toggles and clips.
4. **Given** any number of clips, **When** the user opens the strip's clip menu, **Then** every clip of the open tracks is listed by name and position, and picking one makes it active and scrolls it into view.
5. **Given** a clip bar wide enough, **When** the strip draws, **Then** it shows the clip's name; the active clip has the ink-1 outline used for a selected clip.

---

### User Story 8 - Draw MPE expression with the same tools (Priority: P2)

A player who records with an MPE controller opens a note's Bend lane to fix a slide. Today the
expression lanes have their own gestures: drag on a note's span to draw freehand, ⌥ for a
straight line, double-click to add or delete a point. After the change the palette works there
too: Select moves and box-selects points, Draw draws freehand, Line draws a ramp in the chosen
shape, Paint sets one value per step, Erase wipes points, all within the note's span.

**Why this priority**: The tools are asked for wherever values are drawn; MPE is the lane where
precise shapes matter most and where today's gestures are least discoverable.

**Independent Test**: On a note with MPE expression, pick each tool in turn in the Bend,
Pressure and Slide lanes and draw; each gesture is one undo step and plays back as drawn.

**Acceptance Scenarios**:

1. **Given** the Bend lane and Draw, **When** the user drags across a note's span, **Then** the curve follows the pointer within that note, clamped to the Bend range shown in the lane.
2. **Given** Line with Curve shape, **When** the user drags from one point to another inside a note, **Then** a bent ramp is written as points between them.
3. **Given** Erase, **When** the user drags over expression points, **Then** those points go; a note whose curve is left empty returns to the neutral value.
4. **Given** Select, **When** the user box-selects points across a note and drags, **Then** they move together, kept inside the note's span.
5. **Given** any tool, **When** the user uses today's gestures (⌥-drag for a straight line, double-click to add or delete a point, right-click for Clear), **Then** they behave as today.

---

### User Story 9 - Bend the curve between two points (Priority: P2)

A user drawing a filter sweep in a controller lane wants an ease-in between two points without
adding ten points. After the change, dragging a segment up or down bends it, as the audio
envelope and the arrangement's automation already allow; a double-click on the segment makes it
straight again.

**Why this priority**: Bending one segment replaces most hand-drawn curves and makes Line more
useful (draw two points, bend the line).

**Independent Test**: In a CC lane, add two points, drag the segment between them up; the line
bends, plays back bent, and a double-click straightens it.

**Acceptance Scenarios**:

1. **Given** two points in a controller lane with Select or Draw, **When** the user drags the segment between them (away from the points), **Then** the segment bends toward the pointer and the value readout shows the bend.
2. **Given** a bent segment, **When** the user double-clicks it, **Then** it is straight again.
3. **Given** a segment between two equal values, **When** the user drags it, **Then** nothing bends (there is no curve between equal values).
4. **Given** the audio envelope, the clip envelopes or the arrangement automation, **When** the user bends a segment, **Then** it works the same way and with the same cursor as in the piano roll's lanes.

---

### User Story 10 - Set a clip's start, length and loop from the Clip section (Priority: P2)

A user wants an arrangement clip to start on bar 9, last four bars and repeat its first bar.
Today the Clip section shows Start, Length and Loop but none of them can be changed — the
values are read-outs and the Loop switch is greyed — so the user has to drag the clip's edges
and loop handle in the arrangement. After the change, the user types into Start and Length (or
drags them), and turns Loop on or off and sets the loop's length, right in the panel.

**Why this priority**: The section has promised these controls since the first clip editor;
they are the quickest way to set exact clip geometry, and the panel is where users look for them.

**Independent Test**: Open an arrangement MIDI clip, type `9.1.1` into Start, `4.0.0` into
Length, turn Loop on and set its length to `1.0.0`; the clip moves to bar 9 in the arrangement,
is four bars long and plays its first bar four times. Undo takes back each change in turn.

**Acceptance Scenarios**:

1. **Given** an arrangement MIDI clip open in the editor, **When** the user types a position into Start (or drags it), **Then** the clip moves there in the arrangement, its notes move with it, and the editor follows.
2. **Given** that clip, **When** the user types a length into Length (or drags it), **Then** the clip's end moves (its start stays), as dragging its right edge in the arrangement does.
3. **Given** a clip with Loop off, **When** the user turns Loop on, **Then** the clip repeats its content from the clip's start; the loop length shows next to the switch and can be typed or dragged; Length then sets how many times it repeats.
4. **Given** a looping clip, **When** the user turns Loop off, **Then** the clip keeps its length and plays its notes once.
5. **Given** a new start or length that would make the clip overlap the next clip on the track, **When** the user confirms it, **Then** the change is refused as the arrangement refuses it, and the read-out returns to the clip's value.
6. **Given** a Session slot clip, **When** the user opens the Clip section, **Then** Length (the slot's loop length) can be set; Start is not shown and Loop shows on and unavailable, because a slot always loops.
7. **Given** any of these changes, **When** the user presses Undo, **Then** exactly that change is taken back.

---

### Edge Cases

- A clip from a Session slot: the same tools and panel apply; Clip/Track and loop rules stay as they are today (a slot always loops; its Length sets the loop).
- Several clips open in the editor at once (multi-clip editing): tools act on the clip the pointer is over, as editing does today.
- Draw or Paint lands on existing notes of the same pitch: today's replace-on-land behaviour applies (the covered notes are cut or removed, shown faint until the gesture ends).
- A drag that leaves the visible grid: the view scrolls as it does for a drag today, and the gesture continues.
- Line in the grid with Step coarser than the line's length: at least the two end notes are placed.
- Split on a point that is not inside any note, or exactly on a note's start or end: nothing happens.
- Mute on audio: not offered (the palette shows only the tools the current editor can use: audio has Select, Draw, Line, Erase and Split).
- Keep drawn notes in the scale while the scale is off: the switch has no effect and shows as unavailable.
- An editor so short that even one section does not fit (below about 240 px): the section's least-used rows fold into a "More" menu rather than scrolling.
- Text size set to +2 pt in Preferences: the rail threshold is measured from the real section height, so the panel still never scrolls.
- Undo: every gesture (one click, one drag, one chord) is one undo step.
- Track mode on a track with hundreds of clips: the strip still has one row for the track; the clip menu scrolls (it is a menu, not the panel).
- An expression gesture that starts outside every note: it does nothing in the expression lanes (expression belongs to a note); the status line says so.
- Line or Draw in the Bend lane past the bend range: values are clamped to the range, as today.
- Bending a segment while snap is on: the bend is not snapped; only point positions snap.
- A bent segment whose end point is then moved: the bend amount is kept.
- A clip shared with linked copies (same source): Start moves only this clip; Length and Loop change the shared content's loop as the arrangement's own handles do.
- Start typed before bar 1, or Length or loop length of zero: refused; the read-out returns to the clip's value.
- Several clips open (multi-clip or Track mode): the Clip section edits the active clip.

## Requirements *(mandatory)*

### Functional Requirements

**Layout**

- **FR-001**: The clip editor MUST have one header row holding, in order: the view switch, the tool palette, the current tool's options, the snap grid, the scale chip, Fit, Hear and the side-panel toggle.
- **FR-002**: The edit hint MUST move from the header to a status line under the editor; the status line MUST show the current tool's gestures on the left, and the selection summary (MIDI) or the file details and the "Snap needs Warp" note (audio) on the right.
- **FR-003**: The scale switch, key and mode MUST be one header chip: the switch toggles the scale, the rest opens a menu with key and mode.
- **FR-004**: The editor MUST have one side panel with a section rail: Clip, Notes, Scale, Display and Generate for MIDI; Clip, Playback, Warp and Display for audio.
- **FR-005**: The panel MUST show the section picked on the rail with as many of its neighbours stacked around it as fit the panel's height — the sections after it in rail order first, then the ones before — so a tall editor shows every section, a medium one a few, and a short one only the picked section. A click on the rail MUST pick that section and mark it as the one in focus. Generate always shows on its own.
- **FR-006**: The side panel MUST NOT show a scroll bar at any editor height of 240 px or more.
- **FR-007**: The side panel MUST be on the left by default; Preferences › Editing MUST offer Left / Right, applied at once and remembered across restarts. The rail sits on the panel's outer edge on either side.
- **FR-008**: The user MUST be able to hide and show the side panel from the header and from the rail; the editor MUST remember the shown/hidden state and the picked section per editor kind (MIDI, audio).
- **FR-009**: The Hear control MUST be a labelled toggle that uses the picked look when on and the plain look when off.
- **FR-010**: With the scale on, the grid MUST draw in-scale rows, out-of-scale rows and root rows in three distinct shades; the keyboard MUST name the scale's notes, dim the others and mark the root; notes outside the scale MUST carry an out-of-scale mark in addition to their track colour.

**Tools**

- **FR-011**: The header MUST show a tool palette. For MIDI: Select, Draw, Paint, Line, Erase, Split, Mute. For audio: Select, Draw, Line, Erase, Split.
- **FR-012**: Each tool MUST be pickable by click and by a keyboard shortcut declared like every other shortcut, so it is listed on the Preferences › Shortcuts screen and can be re-mapped. The default keys MUST be `1`–`7` in palette order (Select `1`, Draw `2`, Paint `3`, Line `4`, Erase `5`, Split `6`, Mute `7`; audio uses the same number for the same tool). Digits are free in the clip editors today (checked: no digit binding in the key-action catalog or the Tools panel), so no existing key moves.
- **FR-013**: The current tool's options MUST show next to the palette, and only that tool's: Select — Marquee / Lasso; Draw — Length, Velocity, Chord; Paint — Step, Repeat / Up / Down / Random, Velocity; Line — Line / Curve / Steps, Step; Erase — Notes / Lane / Both; Split — Cut at, Every note under the cut; Mute — none.
- **FR-014**: Right-click MUST delete the note or point under the pointer in every tool; Esc MUST pick the primary tool. Today's modifiers keep their meaning in every tool: Ctrl/⌘-drag on a note duplicates it (and sets velocity while placing), Shift-drag while placing sets length, Alt turns snapping off during a drag.
- **FR-014a**: The editor MUST have a **primary** and a **secondary** tool. A click on a palette tool or its key (`1`–`7`) sets the primary; a right-click on a palette tool or Shift + its key sets the secondary; the palette marks both. Holding the **secondary-tool key** (default Tab, re-mappable like every shortcut) makes the secondary tool active for as long as it is held, with its cursor and status-line hint; releasing it returns to the primary. A tap of Tab with no pointer gesture during it MUST keep today's meaning (cycle the detail panel's tabs). The defaults are Select as primary and Draw as secondary; choosing the same tool for both is allowed and makes the hold do nothing. When the secondary tool is one the current editor does not offer (Paint or Mute in the audio editor), the hold does nothing there.
- **FR-015**: The primary tool MUST be remembered for the rest of the session across clips, editors and the docked/detached editor; after a restart the editor MUST start with Select as primary. The secondary tool is a preference and MUST be remembered across restarts. Tool options (FR-013) are remembered across restarts.
- **FR-016**: Select MUST keep today's behaviour: box select (or lasso when picked), move, resize by an edge, Ctrl/⌘-drag copies, Alt-drag ignores the snap grid, double-click on empty grid adds a note and on a note deletes it.
- **FR-017**: Draw MUST place a note with one click at the snapped position, using the Length option (Last used, or a grid value) and the Velocity option; dragging right MUST set its length; pressing on an existing note MUST move it. In a lane Draw MUST set values under the pointer along the drag; on the audio envelope it MUST add and move points.
- **FR-018**: Draw's Chord option MUST place the chosen chord's notes (built up from the clicked pitch) with one click; Off places one note.
- **FR-019**: Paint MUST place one note per Step along a drag, at the pitch under the pointer for Repeat, or stepping up, down or at random through the scale (or chromatically with the scale off); in a lane it MUST set one value per step.
- **FR-020**: Line MUST draw from press to release: in the grid, notes at each Step along the line; in a lane or on the audio envelope, a ramp of the chosen shape (Line, Curve, Steps). A drag starting at an audio clip's edge MUST draw a fade.
- **FR-021**: Erase MUST delete everything its option allows (notes, lane points, warp markers) that the pointer touches during a click or drag.
- **FR-022**: Split MUST cut the clicked note at the "Cut at" position (the snap grid, or the pointer when snap is off); with Shift or "Every note under the cut" it MUST cut every note crossing that time. On audio it MUST split the clip.
- **FR-023**: Mute MUST toggle the mute state of every note touched in one gesture (all to muted if any was unmuted, otherwise all to unmuted). Muted notes MUST not play and MUST look muted.
- **FR-024**: Drawing tools MUST follow the snap grid (and its off state) and today's replace-on-land rule when a placed note covers notes of the same pitch.
- **FR-025**: With the scale on and **Keep drawn notes in the scale** on, notes placed by Draw, Paint and Line MUST land on the nearest scale note; moving and resizing existing notes MUST NOT be constrained.
- **FR-026**: Every gesture MUST be one undo step (named after the tool where the undo system names steps; it does not today — see Implementation notes).
- **FR-027**: With Hear on, Draw and Paint MUST audition each placed note, as placing does today.
- **FR-028**: Editing commands the app already offers to remote control and the Assistant MUST keep working unchanged; this feature adds no new external command.
- **FR-028a**: In the MPE expression lanes (Bend, Pressure, Slide) the palette MUST work on the note under the pointer: Select (move and box-select points), Draw (freehand), Line (Line / Curve / Steps, written as points), Paint (one value per Step) and Erase (points). Split and Mute act on notes and are not offered there. Every gesture MUST stay inside the note's span and the lane's range, and today's gestures (⌥-drag straight line, double-click add/delete, right-click Clear) MUST keep working.
- **FR-028b**: In every lane that stores a curve per segment — the piano roll's controller lanes, the clip envelopes, the audio envelope and the arrangement's automation — dragging a segment away from its points MUST bend it (Select and Draw), and a double-click on a segment MUST straighten it. The gesture, cursor and hit area MUST be the same in all of them. MPE expression stores straight segments; there the Curve shape of Line is the way to draw a bend (no engine change).
- **FR-029**: All new text MUST be translatable like the rest of the app and in sentence case; all new icons MUST come from the app's shared icon set.

**Every control keeps a home**

- **FR-030**: No existing control may be removed. Each MUST be reachable in its new home:

  | Today | New home |
  |---|---|
  | Notes / Envelopes | Header, unchanged |
  | Edit hint | Status line, follows the tool |
  | Hear notes | Header, labelled toggle |
  | Articulation colour chip | Side panel › Display |
  | Fit, snap grid | Header, unchanged |
  | Scale switch, key, mode | Header scale chip |
  | Fold, Remove out of scale | Side panel › Scale |
  | Tools button and the Generate / Transform panel | Side panel › Generate (tool list as a dropdown) |
  | Clip / Track, Start, Length, Loop | Side panel › Clip |
  | Quantize, Strength, Transpose, selection summary | Side panel › Notes (summary also in the status line) |
  | Lane list (Vel, Bend, Pres, Slide, CC, + lane) | Lane tabs, unchanged |
  | Audio Clip, Playback, Warp columns | Side panel › Clip, Playback, Warp; Warp switch and tempo also in a header chip |
  | Audio "Snap needs Warp", file details | Status line |

- **FR-030a**: In Track mode the clip strip MUST give each track one row: the edited track's clips side by side in it, overlapping clips layered (the later on top, with a count on the overlap); a click on a layered spot picks the top clip and a second click steps down.
- **FR-030b**: The clip strip MUST be at most three rows high (the edited track plus two reference tracks); further shown reference tracks MUST move behind a "+N" chip whose menu lists them with their eye toggles. The strip MUST also offer a clip menu listing every clip of the open tracks; picking one makes it active and brings it into view.
- **FR-030c**: Clip bars wide enough MUST show the clip's name; the active clip MUST use the selected-clip outline (ink 1, not orange).
- **FR-031**: Out-of-scale notes MUST be marked with a hatch over their track colour only — no red edge, since red means "error" elsewhere in Nota and an out-of-scale note can be intended.
- **FR-032**: The Clip section's Start, Length and Loop MUST be editable for an arrangement MIDI clip: Start and Length by typing (bars.beats.16ths) and by vertical drag like every value control, Loop by its switch, and the loop's length (shown beside the switch while Loop is on) by typing or drag. Start moves the clip; Length moves its end; Loop on makes the clip repeat its content from its start with a loop as long as the clip; Loop off keeps the length and plays the notes once. Each change MUST be one undo step and MUST follow the arrangement's rules (no overlap with the next clip, no start before bar 1).
- **FR-033**: For a Session slot clip the Clip section MUST offer Length (the slot's loop length, editable); Start MUST NOT be shown and Loop MUST show on and unavailable, with a tooltip saying a slot always loops.
- **FR-034**: The Clip section's values MUST follow changes made elsewhere (dragging the clip, its edges or its loop handle in the arrangement, undo) at once.

### Key Entities

- **Edit tool**: one of Select, Draw, Paint, Line, Erase, Split, Mute; has a name, a shortcut, a gesture hint and a set of options. The editor holds a primary and a secondary tool; the active tool is the secondary while the secondary-tool key is held, else the primary.
- **Tool options**: per-tool values (length, velocity, chord, step, pattern, shape, erase target, cut position); remembered per tool across restarts. The picked tool itself lasts for the session only (FR-015).
- **Panel layout preference**: panel side (Left / Right), shown or hidden, and the picked section, per editor kind.
- **Scale guard**: the Keep drawn notes in the scale switch; meaningful only while the clip's scale is on.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Entering an eight-note phrase takes eight clicks with Draw, against sixteen with today's double-click.
- **SC-002**: A one-bar 16-step run takes one drag with Paint; a one-bar velocity ramp takes one drag with Line.
- **SC-003**: The MIDI clip editor's header uses one row; today it uses two plus a third column with Tools open.
- **SC-004**: At every docked editor height from 240 px up, the side panel never shows a scroll bar, and every control in the control map is reachable in at most two clicks.
- **SC-005**: The audio editor's waveform gains at least 25 % more width at the same window size, with the panel open (today the clip settings take about 40 % of the width).
- **SC-006**: In a hallway test, at least 4 of 5 users tell whether Hear is on and which rows are in the scale on first look, in every colour theme.
- **SC-007**: Every control listed in FR-030 is present after the change (checked against the table, one by one).
- **SC-008**: In Track mode the clip strip is at most three rows high whatever the number of clips or reference tracks, and every clip can be made active in at most two clicks.
- **SC-010**: Setting a clip's start, length and loop to exact values takes typing three values and one switch in the Clip section, without leaving the editor.
- **SC-009**: A two-point ease in a controller lane takes two clicks and one drag (place, place, bend), against five or more hand-placed points today.

## Assumptions

- Text sizes, colours, corners and icons follow `DESIGN.md`; the mockup on the issue is the visual reference. The style guide's "keep every control in place" rule is lifted for this layout change by the approval of #1224, which agreed the control map.
- The audio editor has no display options today, so it has no Display section: in its ADSR mode the panel shows an Envelope section (the attack, decay, sustain and release values) in place of Clip, Playback and Warp. It has no Fit action today either, so its header gets none (FR-004, FR-001 as built in PR 1).
- The editor's undo history, the snap grid, the scale (key, mode, fold) and the generators keep their behaviour; only where they sit changes.
- Replace-on-land, note auditioning and multi-clip editing keep today's rules.
- #554 is folded into step 2; its author is invited to build or review that step.
- Lasso, Paint patterns, the chord stamp, Line in the note grid, Split, Mute and Keep in scale are new behaviour, in scope for step 3.
- The ~420 px in the request is where the picked section stops having room for a neighbour at the default text size; every MIDI section fits at once only from about 700 px. The rule is "stack what fits around the pick", not a number (changed Dec 8 after checking the app: all-or-one showed a single section at most real editor heights).
- No engine change is expected for the tools: they edit clip data through the existing editing paths. Turning a clip's loop off (FR-032) needs one small engine call — the engine can set a clip's loop but not clear it; it is added in step 1 as an additive C ABI function. Lane segments already store a curve; MPE expression points do not, so a per-segment bend there would need an engine change and is left to a follow-up issue.
- Track mode keeps opening the track's arrangement MIDI clips as today; only how the strip lays them out changes.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) — UI-only; edits go through the existing clip-edit commands
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports) — no native change planned
- [x] Engine readability & architecture gates (when touching native code) — not applicable, no native change
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` — no engine change; the design-token, label and icon checks and the shortcut catalog tests must stay green
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned, plus FEATURES.md (nota-features), the user manual (nota-docs) and the Shortcuts screen (nota-shortcuts)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
