# Feature Specification: Change BPM by hand while the tempo is automated

**Feature Branch**: `fix/bpm-transport-and-fields`
**Created**: 2026-12-22
**Status**: Accepted
**Input**: [#1430](https://github.com/nota-daw/nota/issues/1430). "With tempo automation on, BPM can no longer be changed; it should work like the other automations."

Supersedes the read-only transport tempo of specs/099 (FR-009a and the edge case that MIDI
Learn or tap tempo does nothing). Follows the override rules of specs/138.

## User Scenarios & Testing

### User Story 1 - Take the tempo over (Priority: P1)

A producer whose project has Tempo automation wants to hear it slower. They drag BPM in the
transport. The project plays at that BPM and the automation waits.

**Independent Test**: Add tempo points, play, drag BPM, listen past the next point.

**Acceptance Scenarios**:

1. **Given** Tempo automation and automation record off, **When** the user changes BPM,
   **Then** the project plays at that BPM and stays there past later tempo points.
2. **Given** the same, **Then** the Tempo lane is dimmed, Re-enable automation appears, and
   every point of the lane is unchanged.
3. **Given** playback, **When** BPM is changed by hand, **Then** the playhead stays at its bar
   and beat; only the speed changes.

### User Story 2 - Give the tempo back (Priority: P1)

**Independent Test**: After story 1, press Re-enable automation.

**Acceptance Scenarios**:

1. **Given** a tempo taken over, **When** the user re-enables automation (all, or this lane),
   **Then** the tempo follows the lane from the current bar and beat.
2. **Given** a tempo taken over and later given back, **Then** clips are at the same beats as before.

### User Story 3 - Record a tempo move (Priority: P2)

**Independent Test**: Turn automation record on, play, drag BPM, release, play again.

**Acceptance Scenarios**:

1. **Given** automation record on during playback, **When** the user drags BPM, **Then** the move
   is written to the Tempo lane between the press and the release, in one undo step.
2. **Given** the release, **Then** the lane leads again.

### Edge Cases

- Stopped with automation record on: nothing can be recorded, so the change takes the tempo over.
- Pressing the field without changing the value does nothing.
- Undo and redo keep the taken-over tempo in step with the lane's state.
- Saving while taken over keeps the lane; the project opens with the lane leading.
- Aligning the grid to audio in the Tempo lane (specs/099) edits the lane, so it gives the
  tempo back first.
- A scene's own tempo still does not apply while the lane leads.

## Requirements

- **FR-001**: The transport BPM field, tap tempo, the tempo commands and Nota Remote MUST change the tempo while the Tempo lane has points.
- **FR-002**: With automation record off, or the transport stopped, a change MUST take the tempo over until automation is re-enabled.
- **FR-003**: With automation record on during playback, a change MUST be written to the Tempo lane.
- **FR-004**: Taking over, giving back and changing a taken-over BPM MUST keep the playhead's musical position.
- **FR-005**: Taking over and giving back MUST NOT move clips or change lane points.
- **FR-006**: While the lane leads, the BPM field MUST show the tempo under the playhead and a mark that it is automated; while taken over, the overridden mark, as other controls do.
- **FR-007**: The assistant's `set_tempo` MUST follow the same rules instead of failing.
- **FR-008**: Warped audio MUST keep sounding while its stretch for the new tempo is prepared.
- **FR-009**: A project without Tempo automation MUST behave as before.

## Success Criteria

- **SC-001**: A BPM change is accepted in every project, automated or not.
- **SC-002**: The playhead moves by less than one hundredth of a beat at take-over and at give-back.
- **SC-003**: After take-over and give-back, every tempo point and clip position equals its value before.

## Assumptions

- Playback of a project with a fixed tempo keeps its present behaviour on a BPM change (#73).
- The take-over is not saved, as for other automated controls.
