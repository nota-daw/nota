# Feature Specification: Volume fader taper

**Feature Branch**: `feat/452-volume-taper`

**Created**: 2026-12-26

**Status**: Draft

**Input**: User description: "Issue #452 (nota-daw/nota): track volume control, a better dB taper below −20 dB. Agreed on 2026-12-26: every volume fader uses the Fader curve from the mockup, the Mixer included."

**Mockup**: [`mockup.html`](mockup.html) — today's scale beside the new one in the track headers and the Mixer, and where the decibels fall. Agreed: "Fader curve", Mixer faders "Same curve".

## Nota Context

**Feature area**:

- [x] Managed app (C#, `src/managed/*`)
- [x] UI (Avalonia) — follow `DESIGN.md` (Studio)

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md) § Slider,
[`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing

### User Story 1 - Set a quiet level from the track header (Priority: P1)

Someone balancing a quiet part drags the volume in the arrangement's track header. Today
−20 dB sits 7% from the left and everything quieter shares the last few pixels. With the
new scale the quiet range has room.

**Why this priority**: it is the complaint in the issue.

**Independent Test**: drag a header fader through −40 … −10 dB and read the value in it.

**Acceptance Scenarios**:

1. **Given** a track at −20 dB, **When** its header is shown, **Then** the fader's line stands at 41% of the bar.
2. **Given** a track at any level, **When** the fader is dragged along the bar, **Then** the line follows the pointer and the read-out shows the level at that point.
3. **Given** a track at −50 dB, **When** the fader is dragged slowly with Shift, **Then** the level keeps changing and never sticks.
4. **Given** any level, **When** the fader is dragged to the left end, **Then** the track is silent and reads −∞.

---

### User Story 2 - The same track looks the same everywhere (Priority: P1)

The same volume stands at the same point of the travel in the track header, the Session
mixer, the Mixer's full-size strip and the Stereo Map.

**Why this priority**: two scales for one value would make each view contradict the other.

**Independent Test**: set one volume and compare the fader's position in each view.

**Acceptance Scenarios**:

1. **Given** a track at −12 dB, **When** it is seen in those views, **Then** each shows it at the same fraction of its travel.
2. **Given** the Stereo Map, **When** it is open, **Then** its dB grid lines stand where handles at those levels stand.

---

### User Story 3 - A fader follows a fade (Priority: P2)

A volume changed elsewhere (automation, a controller, the assistant, undo) moves every
fader that shows it, down to silence.

**Why this priority**: the wider quiet range makes a fader that stops following visible.

**Independent Test**: fade a track to silence from outside and watch its faders.

**Acceptance Scenarios**:

1. **Given** a fader on screen, **When** its volume fades to silence from elsewhere, **Then** the fader ends at the very bottom and reads −∞.

### Edge Cases

- **Slow and fine drags near silence**: a step too small to matter in gain still counts as travel, so the drag does not stall.
- **Between the bottom and −60 dB**: the read-outs keep their own floors and may show −∞ slightly above the end of the travel.
- **Projects saved before**: the same volumes, drawn at new positions.
- **Volumes above +3.5 dB** (an automation lane reaches +6 dB): the fader stands at the top, as today.

## Requirements

### Functional Requirements

- **FR-001**: Volume faders MUST place a level at the cube root of its gain divided by the maximum gain (1.5, +3.5 dB), and read a position back by the inverse.
- **FR-002**: The scale MUST apply to the volume in the arrangement's track headers, return rows and Master row; the transport's Master fader and its copy in the overflow menu; the Session mixer; the Mixer's full-size strips, Master and Cue included; and the Stereo Map's volume axis with its dB grid.
- **FR-003**: Drags MUST move the fader evenly along its travel: along a bar the line follows the pointer; the vertical drag of a bar keeps its full range over about 140 px; Shift, Ctrl or ⌘ keep the ×0.1 step.
- **FR-004**: A drag MUST keep moving at any level, including fine drags close to silence.
- **FR-005**: A fader MUST follow a volume changed elsewhere to within 0.1% of its travel, and reach the bottom at silence.
- **FR-006**: Sends, the A–B crossfader, quantize strength and every other slider MUST stay linear. The Mixer's compact strips MUST keep their meter's dB scale.
- **FR-008**: The decibel marks beside a full-size Mixer fader MUST stand level with the middle of its cap at that volume: +3.5 (the top of the travel), 0, −12 and −48. A mark with no room on a short fader is left out, +3.5 first.
- **FR-007**: Look, size, read-outs, double-click reset to 0 dB, typed values, undo steps, automation recording, MIDI mapping, stored volumes and the gain range MUST not change.

## Success Criteria

### Measurable Outcomes

- **SC-001**: −40 to −10 dB takes 41% of the travel (20% before); −20 dB stands at 41% (7% before) and 0 dB at 87%.
- **SC-002**: One volume stands at the same fraction of the travel, within 0.1%, in all views of FR-002.
- **SC-003**: Setting any position and reading it back gives the same position and level.
- **SC-004**: A project opened and saved again without edits keeps every volume exactly.

## Assumptions

- Horizontal dragging, the issue's first half, was done in #1311.
- The Cue level takes the same scale as the strips beside it (agreed 2026-12-26).
- A controller or automation value means the same level as before; only the drawn position differs.

## Nota Compliance Checklist

- [x] Every new source file will carry the AGPL-3.0-only SPDX header
- [x] No new dependency
- [x] Audio-thread impact considered: none, volumes reach the engine as before
- [x] Managed/native crossings: no change
- [x] Engine gates: no native code touched
- [x] Smoke-test impact assessed: no engine change; the UI test covers the scale
- [x] User-visible change → `CHANGELOG.md` entry, FEATURES.md and user docs checked
- [x] UI change → follows `DESIGN.md`, whose Slider section gains the scale
