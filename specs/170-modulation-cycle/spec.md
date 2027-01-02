# Feature Specification: Modulation foundation and cycle modulators

**Feature Branch**: `feat/170-modulation-cycle`

**Created**: 2027-01-01

**Status**: In progress

**Issue**: [nota-daw/nota#1539](https://github.com/nota-daw/nota/issues/1539), covering [nota-daw/nota#1249](https://github.com/nota-daw/nota/issues/1249) and [nota-daw/nota#1250](https://github.com/nota-daw/nota/issues/1250)

**Mockup**: [`mockup.html`](mockup.html) — agreed 2027-01-01: Modular's Track view with modulated modulators, LFO, Random and Steps nodes, the cable editor with its curve, several sources on one parameter, Replace, the unit and Retrigger menus and the LFO shape editor, in both themes.

**Input**: User description: "Modulate everything like in Bitwig", narrowed with the user to two parts: the modulation foundation and the cycle modulators.

## Nota Context

**Feature area**:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — engine wrapper, project persistence
- [x] UI (Avalonia) — follow `DESIGN.md`
- [ ] Plugin hosting (`pluginhost/`)
- [ ] Build / packaging / CI
- [ ] Docs only

**Docs**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md), [`CONTRIBUTING.md`](../../CONTRIBUTING.md),
[`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

**Where things stand today** *(for orientation, not a design)*:

- A CV cable can drive a parameter of an instrument, an effect or a MIDI effect. It cannot drive a modulator's parameter or another cable's depth.
- When several cables drive one parameter, each is worked out from the parameter's own value and only the last one is heard.
- An LFO has five shapes, a rate in beats or Hz, Depth and Phase. Its place in the cycle follows from the song position alone.
- There is no step modulator. Random values exist only as the LFO's Rnd shape.

## User Scenarios & Testing

### User Story 1 - Modulate a modulator (Priority: P1)

A musician has an LFO on a filter cutoff and wants its speed to wander. They drag a cable from another modulator onto the LFO's Rate row. Then they drag a Macro onto the LFO's cable, so that one knob sets how deep the LFO reaches.

**Why this priority**: it is the core of both #1539 and #1249, and the new modulators build on it.

**Independent Test**: with the modulators that exist today, drive an LFO's Rate from a second LFO and its cable's depth from a Macro. Both are heard, and survive saving and reopening.

**Acceptance Scenarios**:

1. **Given** a CV cable being dragged, **When** it is over a modulator's row that can be modulated, **Then** the row lights up and the status line names the source and the target. Dropping connects them.
2. **Given** a cable dropped on a modulator's CV input, **When** the parameter list opens, **Then** it can be searched, lists every parameter that can be modulated and marks those already modulated.
3. **Given** a cable being dragged, **When** it is dropped on the diamond of another cable, **Then** it modulates that cable's depth, and the diamond stays visible afterwards.
4. **Given** a modulated parameter, **Then** its row shows its own value, the range it can travel and the value now, and its knob still edits its own value.
5. **Given** an LFO whose rate is modulated, **When** the rate changes, **Then** the LFO carries on from where it is in its cycle, without a jump.
6. **Given** two modulators with Retrigger on Song that drive each other, **When** the song plays, **Then** both keep moving, every value stays in its range, and playing again from the same place gives the same result.

---

### User Story 2 - Add several sources together (Priority: P1)

A musician has a slow LFO on a cutoff and adds a Macro to push the whole movement up. Both are heard.

**Why this priority**: today the first cable goes silent without a word. Everything else in this feature makes several sources on one parameter more common.

**Independent Test**: put two sources on one parameter and hear both. Open a project saved by an earlier version with two sources on one parameter and compare its export with that version's.

**Acceptance Scenarios**:

1. **Given** a parameter with two sources, **When** both move, **Then** the parameter moves by the sum of what each would do alone, held to its range.
2. **Given** such a parameter, **When** it is right-clicked, **Then** every source is listed with its depth, each opens its cable's editor, and another source can be added.
3. **Given** a project from an earlier version with several cables on one parameter, **When** it is opened, **Then** it sounds as it did, and the cables that were not heard are at 0 % depth.
4. **Given** several sources, **When** Remove all modulation is chosen, **Then** all their cables go in one undo step and the parameter returns to its own value.

---

### User Story 3 - Shape each connection (Priority: P2)

A musician sends one LFO to a cutoff and to a reverb's mix. The cutoff should follow it straight, while the reverb should open only near the top. They click the reverb's cable and give it a curve.

**Independent Test**: send one modulator to two parameters with different curves and compare how they move.

**Acceptance Scenarios**:

1. **Given** a cable, **When** it is clicked, **Then** its editor shows Depth, Mode, Curve, the range the target will travel in the target's own units, what modulates the depth, and Remove modulation.
2. **Given** the editor, **When** Linear, Exp, Log or S is picked, **Then** the cable responds that way at once and other cables from the same source do not change.
3. **Given** Draw, **When** a point is dragged, or added or removed with a double-click, **Then** the curve follows. The two end points move only up and down and cannot be removed.
4. **Given** playback, **Then** a marker on the curve shows where the source is now.

---

### User Story 4 - Replace a modulator and keep the patch (Priority: P2)

A musician has patched an LFO to five targets and wonders how steps would sound. They click LFO in the node's header and pick Steps. All five cables stay.

**Independent Test**: patch an LFO with outgoing, incoming and depth cables, replace it with each other kind, and undo.

**Acceptance Scenarios**:

1. **Given** a patched modulator, **When** it is replaced, **Then** its outgoing cables keep their targets, depths, modes and curves, and the node keeps its place.
2. **Given** LFO, Random or Steps, **When** one replaces another, **Then** Rate and its unit, Phase, Retrigger, Min, Max and Amount stay, with the cables into them.
3. **Given** a cable into a parameter the new kind does not have, **When** it is replaced, **Then** that cable is removed and the status line says how many were.
4. **Given** a replacement, **When** it is undone, **Then** the old modulator returns with all its settings and cables in one step.
5. **Given** the Replace menu, **Then** Math and Scope are listed but unavailable, and say which inputs they need.

---

### User Story 5 - Control every cycle the same way (Priority: P2)

A musician sets an LFO to a dotted eighth, makes it restart on each note and limits it to the upper half of its range. The same controls are in the same place on Random and Steps.

**Independent Test**: on each of the three modulators, set every common control and check the output against the note, the song position and the limits.

**Acceptance Scenarios**:

1. **Given** Rate, **When** another unit is picked (note, Hz, ms, seconds or pitch), **Then** the speed stays as close as the new unit allows.
2. **Given** Retrigger on Note, **When** a note starts on the track, **Then** the cycle starts again from Phase. With Note, random phase it starts from a new random place.
3. **Given** Retrigger on Song, **When** playback starts anywhere, **Then** an unmodulated modulator is at the same place in its cycle for that position every time.
4. **Given** Retrigger off, **When** playback starts, stops, loops or moves, **Then** the cycle is not restarted.
5. **Given** Min and Max, **When** the modulator runs, **Then** its output stays between them before Amount scales it.

---

### User Story 6 - Draw an LFO's shape (Priority: P3)

A musician opens the LFO's shape in a window, draws a curve, or takes one from a wavetable, and then bends and folds it.

**Independent Test**: draw a shape, add three warps, change their order, save and reopen. The output matches the drawn result throughout.

**Acceptance Scenarios**:

1. **Given** Draw, **When** points are added, moved or removed, **Then** the LFO follows at once. With Snap on, points land on the grid.
2. **Given** Wavetable, **When** a table and a position are picked, **Then** the LFO plays that frame, and the position can be modulated.
3. **Given** a shape, **When** warps are added, reordered, changed or removed, **Then** they act from top to bottom, and the editor shows the shape before and after them.
4. **Given** a warp, **Then** its amount is also a row on the node and can be modulated.

---

### User Story 7 - Random movement (Priority: P3)

A musician adds Random to a pan. It jumps to a new value on every eighth, and a little Slide after turns the jumps into glides.

**Independent Test**: compare the output with both slides at zero, with each one alone and with both.

**Acceptance Scenarios**:

1. **Given** both slides at 0 %, **When** a step starts, **Then** the output jumps to a new value and holds it until the next step.
2. **Given** Slide after, **When** a step starts, **Then** the output glides to the new value over that time.
3. **Given** Slide before, **When** a step is about to end, **Then** the output starts towards the next value that much earlier.
4. **Given** either slide, **Then** it can be set in % of the step, note length, ms or seconds.

---

### User Story 8 - Step patterns (Priority: P3)

A musician adds Steps, draws sixteen values and sends them to a cutoff. They switch to Trigger to fire an envelope in another device.

**Independent Test**: draw a pattern and check its timing and levels for Hold, Gate and Trigger at several rates.

**Acceptance Scenarios**:

1. **Given** Steps, **When** the musician drags across the graph, **Then** the values of the steps they cross are drawn.
2. **Given** Hold, Gate or Trigger, **When** a step plays, **Then** its value lasts for the whole step, for Gate length, or for about 5 ms.
3. **Given** Hold or Trigger, **Then** Gate length is unavailable and keeps its value.
4. **Given** Min at 0 %, **Then** the output is unipolar; **Given** Min at −100 %, **Then** it is bipolar.

### Edge Cases

- **A parameter is driven from several tracks**: its sources add up like those on one track, and the menu names the track of each.
- **A track that owns modulators is off**: its cables do nothing; cables from other tracks still act.
- **A cable or modulator that is itself a target is deleted**: the cables into it go in the same undo step.
- **A cable dropped where the same source is already connected**: nothing changes and no undo step is made.
- **A cable onto itself**: a cable cannot modulate its own depth, directly or as the same source and target again. A modulator can drive its own parameter; this is the shortest loop.
- **A Math or Scope input** that would close a loop follows the rule from [nota-daw/nota#962](https://github.com/nota-daw/nota/issues/962). This feature does not change it.
- **Min is set above Max**: the other one moves along, so Min never exceeds Max. If modulation would cross them, both meet.
- **Gate or Trigger outside the pulse**: the output is 0 %, or the nearest limit if 0 % lies outside Min–Max.
- **The track gets no notes**: a modulator set to Note runs from where playback started.
- **A short step with long slides**: together they take at most the whole step, in proportion.
- **The number of steps is reduced**: the hidden values come back when it is raised again.
- **The wavetable file is missing**: the LFO keeps the last saved frame and says the file is missing.
- **The target or source disappears during a drag**: the gesture ends, the patch stays as it was and no undo step is made.
- **Undo during playback** restores the patch without stopping the sound.

## Requirements

### Functional Requirements

**Foundation**

- **FR-001**: Every modulator MUST have a CV input. Every continuous value it has MUST accept modulation, including the values of LFO, Random and Steps defined below. Choices (shape, Retrigger, units, step mode), the values of single steps and Scope's view settings MUST NOT.
- **FR-002**: The depth of every cable MUST accept modulation, from −100 % to 100 %.
- **FR-003**: Cables MUST be connectable by dropping on a row, on a CV input followed by a choice in a list, or on another cable's diamond, as in the mockup. Track and Global MUST offer the same connections.
- **FR-004**: Several sources on one target MUST add up: each cable's change is worked out from the target's own value with its own mode, depth and curve; the changes are summed; the result is held to the target's range.
- **FR-005**: The order in which cables were made MUST NOT change the result.
- **FR-006**: Modulators MUST be allowed to drive each other in a loop. A loop MUST run one control step late, MUST stay within every parameter's range and MUST NOT stop or disturb the audio.
- **FR-007**: Each cable MUST have its own response curve: Linear, Exp, Log, S or drawn. Linear MUST be the default and MUST sound as cables do today. A drawn curve MUST take at least 16 points.
- **FR-008**: A modulated row MUST show its own value, its reachable range and its value now. The range MUST count all its sources.
- **FR-009**: The parameter menu MUST list every source with its depth and MUST allow editing each, adding one and removing all.
- **FR-010**: Replacing a modulator MUST follow User Story 4. Depth on the kinds that have it MUST carry over to Amount and back.

**Common controls of LFO, Random and Steps**

- **FR-011**: LFO, Random and Steps MUST share Rate, Phase, Retrigger, Min, Max and Amount, in the same order with the same behaviour.
- **FR-012**: Rate MUST accept a note length (1/64 to 8 bars, with triplets and dotted), Hz, ms, seconds or a pitch. It is one cycle for LFO and one step for Random and Steps. Free rates MUST cover 0.01–20 Hz.
- **FR-013**: Phase MUST accept degrees, a note length, ms or seconds. A full turn is one cycle for LFO, one step for Random and the whole pattern for Steps.
- **FR-014**: Retrigger MUST offer Off, Note, Note with random phase, and Song.
- **FR-015**: A change of rate, by hand or by modulation, MUST NOT make the output jump within a cycle.
- **FR-016**: Exporting the same project twice MUST give the same modulation, random values included. An export MUST start every cycle from Phase.

**The three modulators**

- **FR-017**: LFO MUST keep its five shapes and add a drawn shape and a wavetable frame with a position.
- **FR-018**: LFO MUST take a list of warps, applied in order, chosen from Bend, Skew, Mirror, Fold, Sync, Quantize and Smooth, each with one amount. The same warp MAY appear more than once. At least 16 MUST be possible.
- **FR-019**: Random MUST follow User Story 7.
- **FR-020**: Steps MUST have 1 to 32 steps, 16 by default, and MUST follow User Story 8.
- **FR-021**: Random and Steps MUST be available wherever the other Modular nodes are: the browser's Modular tab and the command palette. Each node MUST fold to its graph, Rate and Amount.

**Projects and safety**

- **FR-022**: Everything above MUST be saved with the project and restored on opening, and MUST survive duplicating a track, freeze, undo and redo.
- **FR-023**: Projects from earlier versions MUST sound the same. An existing LFO opens with Retrigger on Song, Min −100 %, Max 100 % and its Depth as Amount. Of several cables on one target, those that were not heard MUST open at 0 % depth.
- **FR-024**: Each edit MUST be one undo step. A refused or repeated connection MUST make none.
- **FR-025**: The audio thread MUST NOT allocate, lock or do I/O for any of this.
- **FR-026**: Every new text MUST be translatable, and every new control MUST follow the value-control rules in `DESIGN.md`.

### Key Entities

- **Modulator**: a source on a track, with an identity that stays the same when it is replaced. It has a kind, its values and, for LFO, Random and Steps, the common controls.
- **Cable**: joins a source to one target, with a depth, a mode and a curve. Its target is a device parameter, a modulator's value or another cable's depth.
- **Response curve**: a preset, or a list of points, that maps the source to what the cable passes on.
- **LFO shape**: a preset, drawn points or a wavetable frame, followed by an ordered list of warps.
- **Step pattern**: up to 32 values, the number in use, the mode and the gate length.

## Success Criteria

### Measurable Outcomes

- **SC-001**: For a set of reference projects from earlier versions, among them some with several cables on one parameter, exports match those of the previous release within −120 dBFS.
- **SC-002**: With two, four and eight sources on one parameter, the value differs from the sum of the separate changes, held to the range, by less than 0.01 % of the range, whatever order they were connected in.
- **SC-003**: Two exports of a project that uses every new feature are identical.
- **SC-004**: A project that does not use the new features uses no more audio processing time than before, within the measurement's noise. Sixty-four modulators with 128 cables among them play without dropouts at a 64-sample buffer on the reference machine.
- **SC-005**: Replacing a modulator with ten cables keeps all ten and takes two clicks.
- **SC-006**: Every state in the agreed mockup exists in the app and matches it in both Studio themes.

## Out of scope

- Project-level modulators. Cables to other tracks already work.
- MSEG, MIDI CC, MIDI expression, Keytrack, Pitch, CV from audio, and sidechain sources for modulators.
- Button and XY pad.
- Stack, and modulation for each voice separately.
- Rates above 20 Hz and modulation at audio rate.
- New MCP tools for modulators.

## Assumptions

- Modes stay as they are: Add, Multiply and Override. Because changes are summed, Override with another source moves towards its value rather than taking over alone.
- The wavetables offered are those Nota Aurora offers, custom ones included.
- Notes for Retrigger are those that reach the track, as for the ADSR today.
- Removing cables into values a new kind lacks (User Story 4) is the default chosen here; Undo brings them back.
- The Rnd shape stays on LFO, so existing patches and habits keep working.

## Dependencies

- **Automation in Modular** ([nota-daw/nota#1607](https://github.com/nota-daw/nota/issues/1607), `feat/164-modular-automation`) is in progress and covers the same nodes. Both need an LFO whose rate can change without a jump, and both raise the project format version. The plan MUST settle which lands first and use one rule for the LFO's place in its cycle. Automation sets a parameter's own value, and modulation moves around it. Its Depth and Waveform lanes become Amount and Shape.
- **Loops through Math and Scope** ([nota-daw/nota#962](https://github.com/nota-daw/nota/issues/962)) is open and stays a separate change.
- frozenkopf reports a tested version of #1249 and #1250 in #1539. Ask about it before implementation starts.
