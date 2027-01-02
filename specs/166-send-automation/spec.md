# Feature Specification: Send automation and Undo

**Feature Branch**: `feat/166-send-automation`

**Created**: 2027-01-01

**Status**: Draft

**Input**: [#637](https://github.com/nota-daw/nota/issues/637) — restore send automation and Undo/Redo for
manual send changes, on top of the stable return ids from
[#636](https://github.com/nota-daw/nota/issues/636) ([specs/142](../142-stable-automation-lanes/spec.md)).

**Mockup**: [`mockup.html`](mockup.html) — the lane, target menu, automation dots, right-click menu, recording,
override, return deletion, and one to four returns, in both Studio themes. Agreed on 2027-01-01.

**Supersedes**: [specs/069](../069-arrangement-header-sends/spec.md) User Story 3, FR-005, FR-006 and SC-003, which
kept sends out of undo and automation. The rest of specs/069, including when header sends show, stays in force.

## Nota Context

**Feature area**:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.App`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`)
- [ ] Build / packaging / CI (`scripts/`, `.github/`)
- [ ] Docs only

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md),
[`specs/138-automation-discoverability`](../138-automation-discoverability/spec.md) (dots, right-click items, re-enable),
[`specs/009-mix-param-undo`](../009-mix-param-undo/spec.md) (one undo step per mixer gesture).

**Where things stand today**:

- A send lane is bound to its return's stable id and survives deletion, undo, paste and reopening (#636), but it does
  not move the level. The target menu hides it and MCP refuses it.
- A send change from any surface is a live level only. It is not an undo step.
- Volume and Pan already have everything this spec asks of sends. Sends adopt that behaviour; no new control is added.

## User Scenarios & Testing

### User Story 1 - Undo a send change (Priority: P1)

A user overdoes the reverb send and presses Undo. The send goes back to where it was, whichever control moved it.

**Why this priority**: every neighbouring mix control undoes, so a send that doesn't is a trap. It is useful without
automation.

**Independent Test**: Move one send from each surface in turn; undo and redo each move and compare the level.

**Acceptance Scenarios**:

1. **Given** a send at 18 %, **When** the user drags it to 56 % and releases, **Then** one Undo returns it to 18 % and
   one Redo to 56 %, on every surface that shows it.
2. **Given** a send, **When** the user types a value or double-clicks to reset it, **Then** that is one undo step.
3. **Given** a send, **When** a gesture ends at the value it started from, or the same value is typed, **Then** no undo
   step is added.
4. **Given** MCP `set_send` with a new level, **When** it runs, **Then** it adds one undo step; with the current level
   it adds none.
5. **Given** a send change followed by the deletion of an earlier return, **When** the user undoes both, **Then** the
   level returns to the send of the same return, never to another.

---

### User Story 2 - Draw send automation and hear it (Priority: P1)

A user wants the reverb to rise into the chorus. They pick "Send A · Reverb" for the track's lane, draw a ramp, and
the send follows it.

**Why this priority**: this is the request in #637; today the only way is to automate the return's devices.

**Independent Test**: Draw 0 to 100 % over two bars, play and export. The return gets louder in both, and every send
control moves with it.

**Acceptance Scenarios**:

1. **Given** a track in a project with returns, **When** the target menu opens, **Then** it lists one entry per return
   right after Pan, in return order, named "Send A · Reverb". Sends with points also appear in the list at the top.
2. **Given** a send lane with points, **When** the project plays, loops, or the playhead jumps, **Then** the send has
   the lane's value at that position, including curved segments.
3. **Given** a send lane, **When** the project is exported, **Then** the export has the same send moves as playback.
4. **Given** a playing send lane, **Then** the Arrangement header, Mixer, Session mixer and Sends card show the played
   value, and playback adds no undo step.
5. **Given** a send lane without points, **Then** it shows a line at the current level and does not affect the sound.
6. **Given** a send with a lane that has points, **Then** each of its controls has the filled automation dot, and its
   right-click menu offers Show automation, Reset to default and Delete automation.

---

### User Story 3 - Record and override send automation by hand (Priority: P2)

A user performs a delay throw during playback and keeps it, or grabs an automated send to try another level.

**Why this priority**: recording is the natural way to write throws, but drawing already gives the result.

**Independent Test**: Record a send move from each surface, undo it once, then move an automated send with recording
off and re-enable it.

**Acceptance Scenarios**:

1. **Given** automation record on and playback running, **When** the user moves a send, **Then** the move is written to
   that send's lane, which is created if missing.
2. **Given** a recorded move, **When** the user undoes once, **Then** the lane and the level both return to what they
   were before the gesture; Redo brings both back.
3. **Given** automation record off and a send lane with points, **When** the user moves the send, **Then** the hand
   value holds, the lane is dimmed and the dots turn hollow.
4. **Given** an overridden send, **When** the user picks Re-enable automation on the send, in the lane's menu, or
   re-enables all automation, **Then** the send follows its lane again.
5. **Given** two automated sends on a track, **When** one is overridden, **Then** the other keeps playing its lane.

---

### User Story 4 - Automation stays with its return (Priority: P2)

A user deletes a return they no longer need. The automation of the other sends stays on the right returns.

**Why this priority**: sending a track to the wrong effect is an audible fault, and the reason the earlier version was
withdrawn.

**Independent Test**: With four returns and a different lane to each, delete each return in turn, undo, redo, save and
reopen; check the level each return receives.

**Acceptance Scenarios**:

1. **Given** lanes to returns A, B and C, **When** B is deleted, **Then** only B's lanes go; C's lane still drives the
   same return, now labelled B.
2. **Given** that deletion, **When** it is undone, **Then** B returns with its send levels and lanes, and every lane
   drives the return it was drawn for.
3. **Given** a track showing the lane of a deleted return, **Then** it shows Volume instead.
4. **Given** clips or tracks with send automation, **When** they are copied, pasted or duplicated in the project,
   **Then** the envelopes land on the same returns; those of a missing return are left out.
5. **Given** send automation, **When** the project is saved and reopened, **Then** every lane plays on its return.

---

### User Story 5 - Automate sends through MCP (Priority: P3)

An agent asked to "add a delay throw on the last word" writes the send automation itself.

**Why this priority**: useful to agents, and it builds on the stories above.

**Independent Test**: Through MCP only, add a send lane, write points, read them back, render, and remove the lane.

**Acceptance Scenarios**:

1. **Given** a track and a return, **When** a client adds a lane with target `send` and the return's track id,
   **Then** it gets the lane's id; asking again returns the same lane.
2. **Given** a send lane, **When** a client reads, writes or removes it by lane id, or by target and return track id,
   **Then** the call acts on that lane only.
3. **Given** a missing return id, or the id of a track that is not a return, **When** a client adds a send lane,
   **Then** the call is refused with the reason and nothing changes.

### Edge Cases

- **No returns**: the target menu has no send entries and no send controls show, as today.
- **Returns and the master** have no sends, so they offer no send target. Group tracks do, like any other track.
- **Header and mixer strips have room for A and B only** at the 128 px height and in the strips. C and D are reached
  through the target menu and the Sends card, and follow all the same rules.
- **A return deleted while its send is being dragged or recorded**: the gesture ends, and nothing is written to
  another return.
- **An undo step for a track or return that no longer exists** is skipped quietly, as for volume.
- **A send patched in Modular** is the same send: its level follows the lane and shares the undo rules.
- **Frozen tracks**: sends come after the frozen sound, so their automation still plays. Flatten and
  live freeze treat send lanes as they treat volume lanes (see Assumptions).
- **Muted and soloed tracks**: automation moves the level, but does not change what mute and solo let through.
- **Controllers, MIDI-mapped controls and Nota Remote** that already move a send follow the same undo, record and
  override rules. No new mapping is added.
- **Scripts** put a send back themselves today, because undo did not cover it. A send changed by a script now belongs to
  the run's own undo step, and is not restored twice.
- **Send lanes saved by builds that ignored them** open overridden and stay silent until re-enabled (FR-012a).

## Requirements

### Functional Requirements

**Undo**

- **FR-001**: One gesture on a send (a drag, a typed value, a reset) MUST be one undo step from the Arrangement header,
  Mixer, Session mixer, Sends card, Modular, controllers and Nota Remote.
- **FR-002**: An MCP `set_send` that changes the level MUST be one undo step, and its description MUST say so.
- **FR-003**: An unchanged value and a value moved by playback MUST NOT add an undo step.
- **FR-004**: An undo step MUST restore the level of the return it was made for, by that return's stable identity.

- **FR-004a**: Sends changed by one script run MUST undo together with the run's other edits, as Volume does.

**Automation**

- **FR-005**: Each track that can send MUST offer one automation target per existing return, placed and named as in the
  mockup.
- **FR-006**: A send lane with points MUST drive the send level (0–100 %) in live playback and in export, with the same
  timing, curves and smoothness as a volume lane.
- **FR-007**: With automation record on during playback, moving a send from any surface in FR-001 MUST write its lane.
  The envelope and the level MUST undo and redo as one step.
- **FR-008**: With automation record off, moving an automated send MUST override that lane only, until it is re-enabled
  by any of the existing ways.
- **FR-009**: Every send control MUST show the current level, and show the automated and overridden states with the
  existing dots. A control being dragged MUST NOT be moved by playback.
- **FR-010**: The right-click menu of a send MUST offer the existing automation items under the same conditions as
  Volume.

**Destination**

- **FR-011**: A send lane MUST drive only the return it was made for, across deletion of other returns, undo and redo,
  copy, paste, duplicate, and save and reopen.
- **FR-012**: Deleting a return MUST remove its send lanes only. Undo MUST bring back the return, the levels sent to it
  and its lanes.

**MCP**

- **FR-012a**: A project saved before this feature MUST sound as it did: a send lane with points in it opens overridden
  (silent), stays so when the project is saved and reopened, and plays once the user re-enables it. The manual already
  says so (nota-docs#170). Unlike Volume, the overridden state of a send lane is therefore saved.
- **FR-013**: The MCP automation tools MUST accept `send` with the return's track id to add, read, write and remove a
  send lane, and MUST refuse an invalid return with the reason.
- **FR-014**: The MCP tool list MUST stay within its size budget.

**Unchanged**

- **FR-015**: Header sends MUST keep the layout from #472: shown at the Large height, in the same place and size. No
  control is added, moved or removed.
- **FR-016**: Send automation MUST NOT add memory allocation, locks or file access to audio processing.

### Key Entities

- **Send**: how much of a track goes to one return, 0–100 %. Belongs to a track and a return.
- **Send lane**: the automation of one send; bound to the return's stable identity. At most one per track and return.
- **Return**: an effects track that receives sends. Its letter is its position and can change; its identity cannot.
- **Send undo step**: the level before and after one gesture, plus the envelope when it was recorded.

## Success Criteria

### Measurable Outcomes

- **SC-001**: On every surface in FR-001, one Undo reverses one send gesture in 100 % of cases, and one Redo repeats it.
- **SC-002**: The level a return receives from an automated send matches the drawn envelope within 0.1 dB at every
  point, in playback and in export.
- **SC-003**: With four returns and a lane to each, deleting any one, undoing, redoing, saving and reopening leaves
  every remaining lane on its own return in 100 % of cases.
- **SC-004**: All visible controls of a send show the same value within a quarter of a second of a change.
- **SC-005**: A user who can automate Volume can automate a send with the same number of steps.
- **SC-006**: A project without send automation sounds identical to before, and playing one uses no measurably more
  processing time.

## Assumptions

- The order of lanes and the four-return limit stay as they are; more returns is
  [#197](https://github.com/nota-daw/nota/issues/197). The flat menu list suits four, and can be revisited there.
- Mapping a send with MIDI Learn is [#801](https://github.com/nota-daw/nota/issues/801) and out of scope.
- Sends stay post-fader, and the send scale stays linear in percent.
- Mute, solo and clip envelopes are not touched. Session clips get no send envelopes.
- specs/069 does not record why sends were kept out. The reviewed fault in #441 was lanes pointing at a return by
  position; #636 fixed it, so this spec treats the decision as open to change, as #637 asks.
- Flatten and live freeze carry the send levels to the new track today, but no automation lanes, those of Volume
  included. This spec keeps sends equal to Volume there; carrying mixer lanes over would be a change of its own.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header
- [x] No new dependency
- [x] Audio-thread impact considered: send lanes are read on the audio thread like volume lanes (AR-4, AR-5, AR-6): snapshot reads only, see [plan.md](plan.md)
- [x] Managed/native crossings go through the pure C ABI only (AR-7): no call is added, see [contracts/engine.md](contracts/engine.md)
- [ ] Engine readability and architecture gates, strict warnings, `clang-format -i` on modified native files
- [x] Smoke-test impact: the specs/069 checks that sends stay out of undo and automation are replaced; playback, export, undo, recording, return deletion and MCP are added
- [x] `CHANGELOG.md` `[Unreleased]`, `FEATURES.md` (it says a send "is not an undo step") and the user manual
- [x] UI follows `DESIGN.md` and the agreed mockup
