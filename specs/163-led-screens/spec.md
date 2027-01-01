# Feature Specification: LED screens that show what plays and what each knob does

**Feature Branch**: `feat/led-screens`

**Created**: 2026-12-31

**Status**: Draft

**Input**: Issue [nota-daw/nota#1597](https://github.com/nota-daw/nota/issues/1597): review the LED screens and knob pages of Nota Remote and the on-screen controller, and redo the ones that do not work. Show the wave of a Drum Rack pad as it plays, and the audio playing now on audio tracks and groups. Bring groups into Nota Remote's track selection.

**Mockup**: [`mockup.html`](mockup.html) — fourteen new screens beside today's, a verdict on each of the 107 pages, and the track list. Agreed on 2026-12-31.

## Nota Context

**Feature area**: Managed app (the display pictures and knob pages are made in Nota), with changes in Nota Remote's track list and device steps. The on-screen controller shows the same pictures.

**Builds on**: [`specs/114-remote-led-display`](../114-remote-led-display/spec.md) and [`specs/151-onscreen-controller`](../151-onscreen-controller/spec.md). Their rules on size, brightness levels, data rate, permissions and following stay in force.

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md), [`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See and shape the pad that plays (Priority: P1)

A producer has a Drum Rack on the track and hits the snare pad. The display shows the snare's wave with the playhead running across it, and the eight knobs are the snare's own: volume, pan, tune, decay, start, end, cutoff and resonance. They move End and see the end marker move.

**Why this priority**: Asked for by name. Today a hit shows nothing, and the knobs are eight unnamed macros.

**Independent Test**: Load a Drum Rack with different samples on several pads, play them, and check the picture and the knobs against the pad.

**Acceptance Scenarios**:

1. **Given** a Drum Rack with samples, **When** a pad is played, **Then** the display shows that pad's sample, name and number, with a playhead that starts and ends with the sound.
2. **Given** the shown pad, **When** Start or End is turned, **Then** its marker moves on the wave and the part outside is dimmed.
3. **Given** several pads sounding at once, **When** the user looks at the pad map, **Then** every sounding pad is lit and the shown one is outlined.
4. **Given** a pad that holds a synth or a plug-in, **When** it is played, **Then** the display shows the shape of its last hit.
5. **Given** a rack with no pads filled, **When** it is selected, **Then** the display says that samples can be dropped on the pads.
6. **Given** the Pad page, **When** the user goes to the next page, **Then** the rack's macros are there as before.

---

### User Story 2 - See the audio playing on a track or group (Priority: P1)

A player steps to a vocal track. The display shows the clip under the playhead, bright where it has played and dim where it is still to come, and the knobs set volume, pan and sends. They step to the drum group and see its summed sound rolling by, with a small meter for each member.

**Why this priority**: Asked for by name. Today these tracks show "NO DEVICES" and eight dead knobs.

**Independent Test**: Play a project with an audio track and a group and step between them.

**Acceptance Scenarios**:

1. **Given** an audio track with a playing clip, **When** it is selected, **Then** the display shows that clip's wave, name and position.
2. **Given** the playhead between two clips, **When** the transport runs, **Then** the display counts down to the next clip.
3. **Given** the track is recording, **When** sound comes in, **Then** the take grows behind the playhead.
4. **Given** a group, **When** its members play, **Then** the display shows the group's own output, left above and right below, and a meter per member.
5. **Given** either screen, **When** a knob is turned, **Then** the track's volume, pan or send changes in Nota and can be undone like the same change in the mixer.
6. **Given** a track with effects, **When** the user steps to the next device, **Then** the effects follow after the Track entry in chain order.

---

### User Story 3 - Reach groups from Nota Remote (Priority: P1)

A player opens the track list on the phone and finds the drum group above its members. They choose it and get its screen and its effects. When they select a group in Nota, a phone that follows Nota goes there too.

**Why this priority**: A defect. Groups cannot be chosen in Remote, and their effects cannot be reached.

**Independent Test**: In a project with a group that has an effect, choose the group from the list, then by selecting it in Nota.

**Acceptance Scenarios**:

1. **Given** a project with groups, **When** the track list opens, **Then** each group is listed above its members, and the members are indented.
2. **Given** a phone that follows Nota, **When** a group is selected in Nota, **Then** the phone shows that group.
3. **Given** a group with effects, **When** the group is chosen, **Then** its effects can be reached with the device steps.
4. **Given** the phone is on Keys or Pads, **When** a group is chosen, **Then** the phone opens Macros on the group's Track screen.

---

### User Story 4 - Trust what the display says (Priority: P1)

A sound designer turns Volt's cutoff and reads the real frequency. They switch the filter to high-pass and the curve changes to match. A flat EQ-3 is drawn flat.

**Why this priority**: A wrong picture is worse than none. The other screens depend on real values.

**Independent Test**: For each built-in device, compare the values and shapes on the display with the device card.

**Acceptance Scenarios**:

1. **Given** any built-in instrument, **When** a knob is turned, **Then** the display shows the same value and unit as the device card.
2. **Given** a filter, **When** its type or slope changes, **Then** the drawn curve changes to match.
3. **Given** EQ-3 with all gains at 0 dB, **When** it is shown, **Then** the curve is flat.
4. **Given** a sampler with a loaded sample, **When** it is shown, **Then** the wave is that sample's.
5. **Given** no notes are playing, **When** an envelope is shown, **Then** no playhead moves along it.

---

### User Story 5 - Use Twin from the knobs (Priority: P2)

A player opens Twin and sees the pad, the wave between sides A and B, and the four macros, with nothing printed over anything. Eight pages, in the order of the card's tabs, take them to oscillators, filters, envelopes, LFOs, effects and the sequencer.

**Why this priority**: The user's own example of a screen that fails.

**Independent Test**: Walk Twin's eight pages and turn every knob.

**Acceptance Scenarios**:

1. **Given** Twin on Play, **When** Morph, the pad or a macro is moved, **Then** its own part of the picture moves and no parts overlap.
2. **Given** the Filter page, **When** either filter is changed, **Then** both filters are visible, named, and drawn on one frequency axis.
3. **Given** Twin, **When** the user steps through the pages, **Then** they are Play, Macros, Osc, Filter, Env, LFO, FX and Seq.

---

### User Story 6 - See every knob's effect on every device (Priority: P2)

A mixer turns Attack on the compressor and sees the gain reduction change slope. They turn a rack macro and read its name. On every device, a strip along the bottom shows where all eight knobs stand.

**Why this priority**: The largest part of the work, and the user's main request: judge the screens and redo those that fail. 

**Independent Test**: For any one device, turn each knob on each page and watch the picture, without the strip.

**Acceptance Scenarios**:

1. **Given** any page, **When** a knob is turned, **Then** its cell on the strip lights up and the top row shows its name and value.
2. **Given** a rack, a plug-in or a page that is only a set of levels, **When** it is shown, **Then** each value has its name, in the same place as its knob.
3. **Given** a multi-page EQ, **When** a page is chosen, **Then** that page's bands are numbered and the turned one stands out.
4. **Given** a compressor with sound passing, **When** it is shown, **Then** the last seconds of level and gain reduction are drawn beside the curve.

### Edge Cases

- A pad is hit while a knob is held: the page stays on that pad until two seconds after the last turn.
- The shown pad is deleted or its sample replaced: the display moves to the new content, or to the empty state, without showing the old wave.
- A very long sample, or a one-dot-short one: the whole region is still shown and the playhead still moves.
- A retriggered pad: the playhead starts again from the beginning.
- An audio file that is missing or still loading: the display names the clip and draws no wave.
- A warped, reversed or looped clip: the wave matches what is heard.
- An empty audio track, or an empty group: the display says so, and the volume, pan and send knobs still work.
- A track with more sends than knobs: further sends are on further pages. With fewer, the spare knobs are shown empty.
- A group inside a group: it is listed and indented under its parent. A group with more members than fit shows as many meters as fit.
- The transport is stopped: waves stand still and no picture is sent repeatedly.
- The user has edited a device's knob pages: their pages are kept, and new default pages do not overwrite them.
- A phone limited to playing notes: it can choose no group, device or knob that it could not reach before.
- An older phone page or remote that does not know the new track entry: it keeps working as it does today.
- A name longer than its space: it is shortened to whole letters, and two names on one page are never shortened to the same text.

## Requirements *(mandatory)*

### Functional Requirements

**Every screen**

- **FR-001**: Every page MUST show a strip along the bottom edge with one cell per knob, showing its position, the turned knob brighter, and unused knobs empty.
- **FR-002**: A picture MUST show only real state: parameter values, loaded material, measured sound or sounding notes. When something is not available it MUST be left out, never replaced with invented data.
- **FR-003**: Values on the display MUST match the device card in number, unit, range and named option.
- **FR-004**: No label or element may be drawn over another so that either cannot be read.
- **FR-005**: The display's size, brightness levels, colour rule and top row MUST stay as in spec 114, and Nota Remote and the on-screen controller MUST show the same picture for the same page.

**Drum Rack**

- **FR-006**: Drum Rack MUST open on a Pad page, followed by its macros.
- **FR-007**: The Pad page MUST show the pad's sample, name, number, start, end, the part already played and the playhead, and a 4 × 4 map of which pads are filled and sounding.
- **FR-008**: The Pad page's knobs MUST be the shown pad's volume, pan, tune, decay, start, end, cutoff and resonance. A knob the pad's content does not have MUST be shown empty.
- **FR-009**: The Pad page MUST switch to the pad that sounded last, whether the player or a pattern played it.
- **FR-010**: The page MUST NOT change pad while one of its knobs is held, nor for two seconds after the last turn.
- **FR-011**: A pad without a sample MUST show the measured shape of its last hit.

**Audio tracks and groups**

- **FR-012**: Every audio track, group and instrument track MUST have a Track entry first in its device steps, with volume, pan and sends on the knobs.
- **FR-013**: A track with an instrument MUST still open on the instrument. An audio track or group MUST open on the Track entry.
- **FR-014**: The Track entry of an audio track MUST show the clip being played, its name and position, a countdown between clips, and the growing take while recording.
- **FR-015**: The Track entry of a group MUST show the group's own output over time and a meter per member.
- **FR-016**: Changes made with the Track knobs MUST behave like the same changes in the mixer, including undo and automation.

**Groups in Nota Remote**

- **FR-017**: The track list MUST include groups, above their members, with members indented.
- **FR-018**: A phone that follows Nota MUST follow it to a group.
- **FR-019**: A group's effects MUST be reachable with the device steps, in chain order.
- **FR-020**: Choosing a group on Keys or Pads MUST open Macros on the group's Track entry.

**Devices**

- **FR-021**: Twin MUST have the pages Play, Macros, Osc, Filter, Env, LFO, FX and Seq, drawn as in the mockup where it shows them.
- **FR-022**: The devices drawn in the mockup MUST match it: racks and plug-ins, Volt, Sampler, EQ-8, EQ-3, Compressor, Valve, Shutter and Delay. Synth, Bass, Pentad, Monolith, Consort, Sampler, Mosaic and Aurora MUST use Volt's layout for their filter and envelope.
- **FR-023**: Every other page marked "Redraw" or "Fix" in the mockup's list of 107 MUST have the problem named there removed.
- **FR-024**: Racks, plug-ins and pages that are only a set of levels MUST show each value's name in the position of its knob.
- **FR-025**: Pages of one device MUST differ in what they point out, so that the picture tells which page is open.
- **FR-026**: Where a setting makes a knob ineffective, such as free time while sync is on, the page MUST offer the setting that is in effect.
- **FR-027**: Knob pages that the user has edited MUST be kept as they are.

**Limits**

- **FR-028**: The new screens MUST keep spec 114's limits on data rate, on idle sending and on audio-thread work.

### Key Entities

- **Screen**: the picture of one page, made from the page's knobs and the live state it needs.
- **Knob page**: up to eight parameters with a name, belonging to a device, a pad or a track.
- **Track entry**: the first item in a track's device steps. It stands for the track itself: what it plays, and its volume, pan and sends.
- **Shown pad**: the Drum Rack pad the Pad page is about.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the bottom strip and the top row left out, at least 90 % of used knob slots visibly change the picture, up from 61 %. Slots that act only on live sound are measured with sound playing.
- **SC-002**: On every built-in device, every value on the display agrees with the device card.
- **SC-003**: None of the 107 pages shows invented data, overlapping labels or two identical shortened names.
- **SC-004**: A pad's wave appears within 100 ms of the hit on the local network.
- **SC-005**: In a project with groups, every group and every one of its effects can be reached from the phone alone.
- **SC-006**: Every audio track and group shows a picture and working volume and pan knobs, never "NO DEVICES".
- **SC-007**: Three phones watching moving screens cause no new audio dropouts and stay within spec 114's data limit per phone. With nothing playing or moving, no pictures are sent.

## Assumptions

- **Delivery**: the feature ships in one pull request, built in the order given in `tasks.md`.
- **Scope of verdicts**: the mockup draws fourteen screens. The rest of the 107 pages are fixed from the list, without a new mockup, unless a redraw departs from the layouts agreed there.
- **Measured figures**: the 61 % comes from devices at their defaults with no sound playing, so it includes some knobs that act only on live sound.
- **Hardware controllers**: they share the devices' knob pages with the display, so the new default pages reach them too. The Pad page and the Track entry are only on Nota Remote and the on-screen controller: hardware has its own volume, pan and send modes.
- **Buses**: returns and the master are out of scope, as is changing the display's size.
- **Synth pads**: the engine reports a peak level per pad, not its waveform, so a pad without a sample shows the level of its last hit over time.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI only (AR-7); managed imports stay in `Nota.Engine/Interop`
- [ ] Engine readability & architecture gates, if native code is touched, including `clang-format -i` on every modified file
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned, with FEATURES.md and the user docs
- [ ] UI change → follows `DESIGN.md`
