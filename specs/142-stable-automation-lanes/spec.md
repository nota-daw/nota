# Feature Specification: Stable automation lanes and return-bound send lanes

**Feature Branch**: `feat/636-stable-automation-lanes`

**Created**: 2026-12-21

**Status**: Implemented

**Input**: User description: "Issue #636 (nota-daw/nota): Automation lanes addressed by what they control, with return lanes tied to the return, not its position. (1) MCP tools get_automation_points, set_automation_points and remove_automation_lane address a lane by what it controls (track + target + device/parameter) or by a stable lane id instead of positional laneIndex; add_automation_lane returns that id. (2) In the engine, a lane that targets a return stores a stable return id rather than the return's position, so deleting a return no longer shifts active lanes and pasted send envelopes land on the right return. Groundwork for automatable sends (#637); related to #627 (unknown MCP targets falling back to volume). Area: mixer / routing / automation. Milestone 0.63.2." (now 0.64.2)

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation (MCP tools, `Nota.Engine` wrapper, project persistence)
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [x] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [x] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [x] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Where things stand today** *(for orientation, not a design)*:

- Every automation lane on a track is reached by its position in that track's lane list. The
  MCP tools `get_automation_points`, `set_automation_points` and `remove_automation_lane` take
  that position; `add_automation_lane`, `add_instrument_param_automation` and
  `add_plugin_param_automation` return it. Removing a lane renumbers every lane after it.
- A send lane names its return by the return's position among the returns. When a return is
  deleted, the engine renumbers the send lanes that pointed past it and drops the lanes of the
  deleted return. Copy, paste and duplicate match send envelopes by that position too.
- Since specs/069 a send is not an automation target: a send lane exists in the model but does
  not move the level, and the MCP refuses `"send"`. Bringing sends back as a target is #637,
  not this spec.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - An agent edits the lane it means, by an id it was given (Priority: P1)

An agent (or script) driving Nota over MCP adds an automation lane, writes breakpoints into it,
reads them back and later removes it. It keeps the lane id that adding the lane returned and
uses that id for every later call. Removing, adding or reordering other lanes on the same track
in between does not change which lane that id reaches.

**Why this priority**: This is the failure reported in #636: an agent assumed a lane number,
an earlier lane had gone, and filter values were written into the volume lane. A stable id
removes the guessing for every caller at once.

**Independent Test**: On one track, add a volume lane and a device-parameter lane, keep both
ids, remove the volume lane, then write points through the device-parameter lane's id. The
points land on the device-parameter lane and the track volume is unaffected.

**Acceptance Scenarios**:

1. **Given** a track, **When** an agent adds any automation lane (volume, pan, device parameter, MIDI effect parameter, plugin or instrument parameter, MIDI controller, tempo on the master), **Then** the call returns the lane's id, and `list_automation` shows that same id on the lane.
2. **Given** two lanes on a track with known ids, **When** the earlier lane is removed, **Then** the later lane keeps its id and every call made with that id reads, writes or removes that lane.
3. **Given** a lane id, **When** the project is saved, closed and reopened, **Then** the lane has the same id.
4. **Given** an id that does not name a lane on the given track (removed, never existed, belongs to another track), **When** an agent reads, writes or removes with it, **Then** the call fails with a message saying the lane was not found, and nothing on the project changes.
5. **Given** an edit made through a lane id, **When** the person presses Undo, **Then** the edit is undone, and after Redo the same id reaches the same lane again.

---

### User Story 2 - An agent finds a lane by what it controls (Priority: P2)

An agent that did not create a lane, or lost its id, wants "the cutoff lane of the Auto Filter
on track 3". It names the track, the target and, where the target needs one, the device and
parameter. Nota resolves that to the one lane it describes, or says there is none.

**Why this priority**: Agents usually think in terms of "the track's volume" or "this device's
cutoff", not lane numbers or ids. It also lets an agent check whether a lane already exists
before adding one.

**Independent Test**: On a track with a volume lane and a device-parameter lane, read points by
"target = device parameter, device = the filter, parameter = cutoff" and get the cutoff lane's
points; read by "target = pan" and get a clear "no such lane" answer.

**Acceptance Scenarios**:

1. **Given** a track with a lane for a target, **When** an agent reads, writes or removes by that target description, **Then** the call acts on that lane, the same as calling with its id.
2. **Given** a track without a lane for the described target, **When** an agent reads or removes by that description, **Then** the call fails with "no such lane" and nothing changes.
3. **Given** a description that is incomplete for its target (a device parameter without the device or parameter, a MIDI controller without the controller), **When** the call is made, **Then** it fails with a message naming what is missing.
4. **Given** a call that gives both a lane id and a target description that disagree, **When** it is made, **Then** it fails and nothing changes.
5. **Given** an unknown target name, **When** any lane call is made with it, **Then** it fails with a message listing the valid target names (never falls back to volume — the add-lane half of this is #627).

---

### User Story 3 - A send lane stays with its return (Priority: P2)

A person (or agent) has send envelopes on tracks that feed several returns. They delete a
return, reorder or add returns, copy and paste clips or tracks with send envelopes, or save and
reopen the project. Each send envelope stays bound to the return it was drawn for, and the
envelopes of a deleted return go with it.

**Why this priority**: These were the two P1 review findings on #441 — a deleted return
shifted active lanes, and pasted send envelopes landed on the wrong return. It is also the
ground #637 needs before sends can be automated again.

**Independent Test**: With returns A, B and C and a track that has send envelopes to B and C,
delete A. The envelope that was B's is still B's and the one that was C's is still C's; undo
restores A with no envelope moved.

**Acceptance Scenarios**:

1. **Given** send lanes to returns B and C, **When** return A (earlier in the list) is deleted, **Then** the lanes still name B and C.
2. **Given** a send lane to return B, **When** return B is deleted, **Then** that lane is removed with it, and Undo brings back both the return and the lane, bound to it.
3. **Given** a send lane to return C, **When** returns are added or their order changes, **Then** the lane still names C.
4. **Given** send envelopes copied from a track or clip, **When** they are pasted or duplicated within the same project, **Then** each lands on a lane for the same return it came from.
5. **Given** send envelopes for a return that does not exist where they are pasted, **When** the paste happens, **Then** those envelopes are left out and the rest of the paste goes through.
6. **Given** a project saved before this change with send lanes, **When** it is opened, **Then** every send lane is bound to the return it pointed at by position when it was saved.
7. **Given** any of the above, **When** playback runs, **Then** send levels behave exactly as before (send lanes still do not move the level until #637).

---

### Edge Cases

- A lane inside a rack chain (nested lane): it gets an id like any other lane and is reached by it; reaching it by target description is not required.
- A track is duplicated: the copy's lanes get new ids; the source keeps its own.
- Two lanes that would match one description cannot exist (adding the same target returns the existing lane today); if a loaded project still has duplicates, a description call fails as ambiguous and asks for the id.
- The device a device-parameter lane follows is moved or removed: the lane's id does not change while the lane exists (the existing device-remap rules decide whether it stays).
- Master track lanes (tempo, pan, its own devices) take ids the same way; master volume automation keeps its own call and is not part of this.
- A return track deleted and re-created with the same name is a new return; old send lanes do not come back to it.
- Paste into another open project: send envelopes have no return to bind to and are left out (see US3-5).
- A caller that has not updated still sends `laneIndex`: for this release it keeps working by position (FR-009); the id and the position are separate arguments, so one is never read as the other.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Every automation lane MUST have an id that is unique within its project and never reused for another lane in that project.
- **FR-002**: A lane's id MUST NOT change when other lanes are added, removed or reordered, when devices or returns change, on undo/redo of other edits, or across save and reopen.
- **FR-003**: Every MCP call that adds a lane (`add_automation_lane`, `add_instrument_param_automation`, `add_plugin_param_automation`) MUST return the lane id. When the lane already existed, it MUST return that lane's id.
- **FR-004**: `list_automation` MUST report each lane's id alongside what it controls.
- **FR-005**: `get_automation_points`, `set_automation_points` and `remove_automation_lane` MUST accept a lane id and act on exactly that lane.
- **FR-006**: The same three calls MUST also accept a lane described by what it controls — track plus target, and the device / parameter / controller the target needs — and act on the one matching lane.
- **FR-007**: A lane call whose id or description names no lane, names it ambiguously, or is incomplete MUST fail with a message saying which, and MUST leave the project unchanged.
- **FR-008**: Lane calls MUST refuse an unknown target name with a message listing the valid names.
- **FR-009**: The positional `laneIndex` argument MUST keep working for one release as a deprecated fallback: a call that gives only `laneIndex` acts on the lane at that position, as today, and its tool description marks the argument deprecated in favour of the lane id. A call that gives a lane id or a description ignores no argument silently: giving `laneIndex` together with an id or description that names a different lane fails (FR-007). The fallback is removed in the release after; a follow-up issue tracks that.
- **FR-010**: A send lane MUST be bound to its return by the return's identity, not its position among the returns.
- **FR-011**: Deleting a return MUST remove only the send lanes bound to it; other send lanes MUST keep their return. Undo MUST restore the return together with its lanes.
- **FR-012**: Adding or reordering returns MUST NOT change which return any send lane is bound to.
- **FR-013**: Copy, paste and duplicate of send envelopes within one project MUST land them on lanes for the same return; envelopes whose return is absent at the target MUST be left out without failing the rest.
- **FR-014**: Projects saved before this change MUST open with every send lane bound to the return its saved position pointed at, and MUST save in the new form.
- **FR-015**: Audio behaviour MUST NOT change: no automation target gains or loses effect on playback, and the audio thread does no extra allocation, locking or I/O to resolve lanes or returns.

### Key Entities

- **Automation lane**: one envelope on a track (or nested in a rack chain); has an id, a target, the device / parameter / controller the target needs, and its breakpoints.
- **Lane id**: a project-wide identity for a lane, returned when the lane is made and kept for its life.
- **Lane description**: track + target + its device / parameter / controller; names at most one lane.
- **Return**: a return track; already identified by its track id, which stays the same while returns are added, removed or reordered.
- **Send lane**: a lane whose target is a send; bound to one return by that return's identity.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a scripted run that adds 5 lanes to a track, removes them in random order and writes to the survivors by id after each removal, 100% of writes land on the intended lane and none touch another lane or the track volume.
- **SC-002**: An agent can read the points of "track X, device Y, parameter Z" in one call without first listing lanes.
- **SC-003**: With 4 returns and send lanes to each, deleting any one return leaves the other three lanes bound to their own return in 100% of cases, before and after undo/redo and save/reopen.
- **SC-004**: Pasting send envelopes within a project lands 100% of them on their original return when it exists.
- **SC-005**: Every project in the repository's test fixtures that has automation opens with the same lanes, targets and points as before.
- **SC-006**: No call with a bad lane id, bad description or unknown target changes the project (checked by comparing the project before and after).

## Assumptions

- Lane ids are opaque integers to callers; they only need to be stable within one project.
- Returns already have stable track ids; a send lane binds to that id rather than a new kind of id.
- Lanes nested in rack chains are reached by id; description addressing covers top-level track lanes.
- The Nota UI does not show lane ids; it changes only where it already followed lanes or returns by position and would otherwise break.
- Making sends automatable again is #637 and out of scope. Making `add_automation_lane` refuse unknown targets is #627 and may land with or before this; FR-008 covers the calls this spec changes.
- Master volume automation keeps its own separate calls and is not addressed by lane id here.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [x] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [x] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [x] UI change → follows `DESIGN.md` (Studio design language)
