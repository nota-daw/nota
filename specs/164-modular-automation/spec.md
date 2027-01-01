# Feature Specification: Automation timeline in Modular

**Feature Branch**: `feat/164-modular-automation`

**Created**: 2027-01-01

**Status**: Draft

**Issue**: [nota-daw/nota#1607](https://github.com/nota-daw/nota/issues/1607)

**Mockup**: [`mockup.html`](mockup.html) — agreed 2027-01-01: the timeline under the Track view's graph, its lanes, menus, empty and crowded states, overridden and recording lanes, both themes.

**Input**: User description: "Modular has no automation for CV devices. Show the selected track's timeline (from the Arrangement) on the Modular tab and let me edit automation there for the modular devices, and for the other devices too."

## Nota Context

**Feature area**:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — engine wrapper, project persistence, MCP tools
- [x] UI (Avalonia, `src/managed/Nota.App`) — follow `DESIGN.md`
- [ ] Plugin hosting (`pluginhost/`)
- [ ] Build / packaging / CI
- [ ] Docs only

**Docs**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md), [`CONTRIBUTING.md`](../../CONTRIBUTING.md),
[`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

**Where things stand today** *(for orientation, not a design)*:

- A track's automation is edited in the Arrangement only. One row shows one lane at a time.
- CV nodes (LFO, envelope follower, MIDI→CV, ADSR, Macro, Math, CV Scope) live on a track and
  have parameters, but none of them can be an automation target.
- An LFO has no memory: where it is in its cycle follows from the song position and its rate
  alone. Changing the rate therefore moves it to another place in the cycle at once. By hand
  that is one small jump; along a rate envelope it would be a jump on every step.

## User Scenarios & Testing

### User Story 1 - Automate a CV node (Priority: P1)

A musician has an LFO on a filter cutoff and wants it to speed up into the drop. They draw an
envelope for the LFO's Rate and, in playback, the wobble accelerates smoothly along it.

**Why this priority**: it is the capability that is missing; everything else is where it is edited.

**Independent Test**: give an LFO's Rate an envelope from 1 Hz to 8 Hz over four bars and play.
The LFO speeds up with no jump in its output, and an export has the same modulation.

**Acceptance Scenarios**:

1. **Given** a CV node with an envelope on a parameter, **When** the song plays, **Then** the parameter follows the envelope and the node's output changes with it.
2. **Given** an envelope on an LFO's Rate, **When** the rate rises or falls, **Then** the LFO continues its cycle from where it is, without a jump.
3. **Given** the same envelope, **When** playback starts from any position or the song is exported, **Then** at a given position the LFO is at the same place in its cycle every time.
4. **Given** automation recording is on, **When** the musician turns a node's knob during playback, **Then** the move is written to that parameter's lane.
5. **Given** recording is off, **When** they turn an automated node's knob, **Then** the lane is overridden until it is re-enabled, as for any device.
6. **Given** an automated node, **When** it is deleted, **Then** its lanes go with it, and Undo brings both back.
7. **Given** a project with automated nodes, **When** it is saved and reopened, or its track is duplicated, **Then** every lane still drives the same node.

---

### User Story 2 - Edit the track's automation under the graph (Priority: P1)

With the patch in view, the musician sees the selected track's timeline below it: the ruler,
the track's clips and one lane for each automated parameter. They draw, bend and move points
there, for CV nodes and for the instrument, effects, MIDI effects, Volume and Pan alike.

**Why this priority**: editing without leaving the patch is the request itself.

**Independent Test**: on a track with an automated LFO and an automated effect, open Modular,
add a point to each lane, switch to the Arrangement and find the same points there.

**Acceptance Scenarios**:

1. **Given** Modular's Track view, **When** a track is selected, **Then** the timeline shows its clips and all its automated parameters, one lane each.
2. **Given** a lane, **When** the musician adds, drags, bends or deletes a point, or selects, moves, copies, cuts, pastes or duplicates a range, **Then** it works as in the Arrangement, and the Arrangement shows the same envelope.
3. **Given** the timeline, **When** they press + and pick a parameter, **Then** its lane opens; a parameter that already has one is revealed instead of added twice.
4. **Given** a clip in the timeline, **When** it is clicked or dragged, **Then** nothing about it changes.
5. **Given** a stepped parameter (Waveform, the MIDI source, the Math operation), **When** its lane is edited, **Then** values snap to its levels and the levels are named.
6. **Given** playback, **When** the playhead moves, **Then** the timeline draws it and each lane's header shows the live value.

---

### User Story 3 - Get from a node to its lane and back (Priority: P2)

The musician right-clicks a knob on a node and picks Show automation: the lane appears in the
timeline, ready to draw in. Picking a lane picks its node, so they always know which box a
curve belongs to.

**Independent Test**: right-click LFO Depth → Show automation: the lane is there, the LFO is
selected and its Depth row is lit. Filter by Node: only that LFO's lanes remain.

**Acceptance Scenarios**:

1. **Given** any automatable control on a node in Modular, **When** Show automation is chosen, **Then** its lane opens in Modular's timeline (shown if it was hidden) and the view does not change to the Arrangement.
2. **Given** a lane, **When** its header is clicked, **Then** its node is selected and the parameter's row is lit.
3. **Given** the Node filter, **When** a node is selected, **Then** only its lanes are listed; with none, the timeline says so.
4. **Given** an automated parameter, **Then** its control carries the automation dot, hollow while overridden.

---

### User Story 4 - Fit the timeline to the work (Priority: P3)

The musician resizes the timeline, hides it to see the whole graph, and finds it the same way next time.

**Acceptance Scenarios**:

1. **Given** the timeline, **When** its top edge is dragged, **Then** it resizes, and the graph keeps a usable minimum.
2. **Given** the Timeline button in Modular's toolbar, **When** it is pressed, **Then** the timeline hides or returns; the state and height are remembered between sessions.
3. **Given** the Global view, **Then** there is no timeline and the button is unavailable.
4. **Given** more lanes than fit, **When** they are scrolled, **Then** the ruler and clips stay in place.

### Edge Cases

- The track has no automation: one line says how to add some. With the Node filter: "No automation on this node yet."
- A lane was opened but has no points: it stays listed for the session while its track is shown, and is not written to the project.
- The LFO is switched between Hz and beats: each has its own Rate lane. The one not in use keeps its envelope and is inert; its header says so.
- The tempo changes along the song: a free-running LFO's automated Rate is per second of the song's time; a synced one's is per beat.
- Rate reaches the ends of its range: values are held to the range the node's knob has.
- A rate envelope is overridden by hand: the LFO runs at the hand-set rate, and may jump once at the take-over and once at Re-enable.
- A node is duplicated in Modular: the copy starts with the same settings and no lanes, as a copied device does.
- The selected track changes, is deleted, or a project is closed while a point is being dragged: the drag ends and nothing is written to another track.
- A project with these lanes is opened in an older Nota: outside our control; the project format version goes up so that it says so.
- A group or return track, or the master: its devices and nodes have a timeline too; it shows no clips where there are none. The master has Tempo and its own Volume among its targets, as in the Arrangement.
- A lane on a device inside a rack is listed and edited like the others.

## Requirements

### Functional Requirements

- **FR-001**: These node parameters MUST be automation targets, each over the range its control has: LFO Waveform, Rate (free, in Hz), Rate (synced, in beats per cycle), Phase, Depth; Envelope follower Attack, Release, Depth; MIDI→CV Source, Smooth, Depth; ADSR Attack, Decay, Sustain, Release, Depth; Macro value; Math Operation, Gain, Offset.
- **FR-002**: What only changes the view (the Scope's settings), the wiring (Math and Scope inputs) and the LFO's Sync switch MUST NOT be offered as targets, and a request to add such a lane MUST be refused.
- **FR-003**: An automated LFO rate MUST leave the LFO's cycle continuous, and where it is in the cycle at a song position MUST depend only on the position, the rate envelope and the tempo.
- **FR-004**: A flat rate envelope MUST sound the same as the same rate set by hand.
- **FR-005**: Node lanes MUST take part in everything device lanes do: playback, recording, override and re-enable, freeze, export, undo and redo, track duplication, and section editing that moves automation along the song.
- **FR-006**: Deleting a node MUST delete its lanes in the same undo step. Other nodes' lanes MUST NOT change what they drive.
- **FR-007**: Node lanes MUST be saved with the project and drive the same node after it is opened. Projects from earlier versions MUST open unchanged.
- **FR-008**: Modular's Track view MUST show the timeline of the selected track as in the mockup: ruler, clips to read only, and one lane per automated parameter with its name, device and live value.
- **FR-009**: Point, curve and range editing in the timeline MUST behave as in the Arrangement, and both MUST show the same data at all times.
- **FR-010**: Lanes MUST be added from + (every target the Arrangement offers, plus CV nodes) and from Show automation on a control in Modular, and deleted from the lane's header or menu.
- **FR-011**: Selecting a lane MUST select its node and light its parameter; the Node filter MUST list only the selected node's lanes.
- **FR-012**: Automated controls on CV nodes MUST carry the same automation mark and right-click items as other device controls.
- **FR-013**: The timeline MUST be resizable and hideable, and MUST remember both. Global MUST have none.
- **FR-014**: The Arrangement MUST also offer and show CV-node targets in its lanes.
- **FR-015**: MCP clients MUST be able to list, add, read, write and remove node lanes, by lane id and by description.
- **FR-016**: The audio thread MUST NOT allocate, lock or do I/O for any of this.

### Key Entities

- **CV node**: a modulation source on a track, with an identity that stays the same while other nodes come and go.
- **Node lane**: an automation lane whose target is a CV node and one of its parameters.
- **Timeline**: the view of one track under the graph: ruler, clips, lanes; its height, visibility and filter are view state, not project content.

## Success Criteria

- **SC-001**: Every parameter in FR-001 can be automated and its envelope is heard.
- **SC-002**: With Rate swept over its full range, the LFO's output never steps by more than its waveform would at the current rate.
- **SC-003**: Playing from the start, playing from the middle and exporting put an automated LFO at the same place in its cycle, to within a thousandth of a cycle, at every position checked.
- **SC-004**: From a knob on a node to the first point on its lane takes two actions and no change of view.
- **SC-005**: An envelope edited in one of the two views reads the same in the other, in every case checked.
- **SC-006**: A project with lanes on each kind of node is the same after save and reopen.

## Assumptions

- Automating a CV cable's depth is out of scope; so is editing clips in Modular.
- Sync is not a target: free and synced LFOs run on different clocks, so switching along the song has no continuous meaning.
- Modular's timeline has its own zoom and scroll; the playhead and edit cursor are the project's.
- Lanes are listed in the order they are kept on the track.

## Nota Compliance Checklist

- [x] Every new source file carries the AGPL-3.0-only SPDX header
- [x] No new dependency
- [x] Audio-thread impact considered: tables are built on the message thread and published with the track snapshot (AR-5, AR-6)
- [x] Managed/native crossings go through the pure C ABI only (AR-7); no JUCE involved
- [x] Engine readability gates apply to the touched files
- [x] Smoke test extended: engine behaviour, persistence, UI
- [x] `CHANGELOG.md`, FEATURES.md and user docs planned
- [x] UI follows `DESIGN.md` and the agreed mockup
