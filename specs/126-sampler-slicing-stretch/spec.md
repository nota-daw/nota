<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Feature Specification — Nota Sampler slicing, stretch and modulation

**Feature branch** `feat/sampler-slicing-stretch`  
**Created** 2026-12-06  
**Scope** [Approved Nota issue #1210](https://github.com/nota-daw/nota/issues/1210)

## Nota Context

The engine, managed application and Sampler card change together. Keep the existing device, card size (`700 × 260`) and project compatibility. Follow [`ARCHITECTURE.md`](../../ARCHITECTURE.md) and [`DESIGN.md`](../../DESIGN.md).

## User Scenarios & Testing

### US1 — Slice and play a stereo break (P1)

A producer drops a loop into Sampler, slices at its attacks, moves an inaccurate cut and plays the pads from MIDI. With the same instrument on a rack pad or chain, the producer can edit slices and audition them from the device editor.

1. With an active sample region, select one of transients, beats, equal regions or manual. The editor displays boundaries and their trigger notes. Manual boundaries are preserved when another automatic pass is applied.
2. Insert, move, remove and undo a cut. Audition stays inside the selected slice, preserves stereo and follows the selected playback mode.
3. Reorder the slice triggers in a MIDI clip. In Trigger mode a short press plays through the slice. In Gate mode a short press releases it.

### US2 — Preserve timing while changing pitch or project tempo (P1)

A producer plays a vocal at two pitches with the same duration, then plays a break that follows the project tempo while the notes are sounding.

1. In Stretch, the root and a note an octave above render one octave apart with equal playback duration.
2. In Sync, with a known source BPM, a tempo change during an existing note changes remaining playback speed while preserving its source position, pitch and remaining length in beats.
3. Both modes support forward and reverse once through the active window or triggered slice. Repitch keeps existing loop modes.

### US3 — Create MIDI and recover work (P2)

A producer creates a clip on the Sampler track starting at the edit cursor. It uses one note per slice at its original relative beat. Save and reopen the project or a preset, or duplicate the device. Source, slice settings and playback options are restored, including Sampler settings inside a rack.

### US4 — Thru playback, slice fades, slice loops and configurable voice limit (P1)

A producer chops a drum break and wants each hit to flow into the remainder of the loop (`Thru`), shape slice attacks/tails with `Fade In` / `Fade Out`, loop individual slices in `Gate` mode, or cap polyphony cleanly.

1. Switching the slice policy to **Thru** plays from the triggered slice start straight through subsequent cut markers up to the active region `End`.
2. Adjusting **Fade In** and **Fade Out** shapes the start and end ramps of triggered slices and non-looping one-shots without clicks.
3. Switching **Slice Loop** on in Gate mode loops the triggered slice within its own boundaries (forward or ping-pong with loop crossfade), in `Repitch`, `Stretch` and `Sync`.
4. Choosing a **Voice limit** (`1–16` in Repitch, `1–4` in Stretch/Sync) caps active polyphonic voices while preserving `Mono` and `Choke`.

### US5 — Multiple Warp algorithms and Warp Markers in Sampler (P1)

A producer stretches rhythmic loops with transient-focused `Beats` mode, vocal phrases with formant-preserving `Complex Pro`, or places/imports Warp Markers to tighten timing inside Sampler.

1. Selecting a Warp algorithm (**Complex**, **Complex Pro**, **Beats**, **Tones**, **Texture**) updates `Stretch` / `Sync` character without breaking duration or tempo tracking. In **Complex Pro**, adjusting **Formants** shifts or preserves vocal timbre independently of pitch.
2. When `Slice` is off in `Stretch` / `Sync`, adding, moving or deleting **Warp Markers** on the Sample waveform time-warps sections between markers against project beats. Dropping a warped audio clip onto Sampler imports its warp markers and source tempo.

### US6 — Slice to Drum Rack directly from Sampler (P2)

After auditioning and refining slices inside Sampler, a producer exports the slice map to a new **Drum Rack** track in one step, preserving each slice's stereo bounds, playback/fade settings, and creating an ordered MIDI clip at the edit cursor without duplicating temporary audio files.

### US7 — Extended modulation and Filter Drive (P2)

A sound designer adds movement and warmth inside Sampler without leaving the device card.

1. In the **Mod** tab, an **LFO** (rate in Hz or tempo-synced beat divisions, waveform, retrigger, and bipolar/positive depths to Pitch, Filter Cutoff, Volume and Pan) modulates sounding voices in real time.
2. A **Pitch Envelope** (Attack, Decay, bipolar Amount ±48 st) shapes note attacks on `Repitch`, `Stretch` and `Sync`.
3. **Filter Drive** adds pre-filter saturation; **Stereo Spread** and **Pan Random** widen voices across the stereo field.
4. All existing projects and presets open with the new modulation depths and drive at neutral defaults, producing identical renders.

### US8 — Pitch Bend and Mod Wheel performance control (P1)

A player performs live or automates expressive leads, basses and slices using standard controller wheels alongside the card.

1. **Pitch Bend** (`±2` to `±24` semitones configurable bend range, spring-centered vertical wheel on the card + `kCtlPitchWheel` MIDI input) smoothly bends playing voices across `Repitch`, `Stretch` and `Sync` without clicks or audio-thread allocation.
2. **Mod Wheel** (`CC1` / `kCtlModWheel`, vertical wheel on the card) scales active LFO depths via `Wheel → LFO` (`0..100%`) and directly sweeps filter cutoff via `Wheel → Cutoff` (`±6 oct`) when a filter type is active.
3. Existing `44`-param presets open with `Bend = 0` (`0.5`), `BendRange = ±2 st`, `ModWheel = 0`, `Wheel → LFO = 0`, `Wheel → Cutoff = 0`, producing identical sound.

### US9 — Sustain Pedal, Aftertouch and MPE expression (P1)

A keyboardist or MPE performer sustains chords with a pedal and shapes held notes individually through pressure and slide.

1. **Sustain Pedal (CC64)** holds released voices in `Poly` and `Mono` modes until the pedal lifts (matching `handlesSustain()` / `Mosaic` semantics) without affecting one-shot `Trigger` / `Thru` slices; a **Pedal** switch enables or bypasses CC64 response.
2. **Aftertouch** (Channel Pressure) and **MPE** (per-note `ExprBend`, `ExprPressure`, `ExprSlide` via `supportsMpe()` / `noteExpression()`) smoothly modulate per-voice pitch bend, filter cutoff (`Slide → Cutoff`, `Pressure → Cutoff`) and voice level (`Pressure → Level`).

### US10 — Dedicated Filter Envelope, 24 dB/oct + Notch filter and Vel → Cutoff (P2)

A sound designer shapes filter brightness independently from volume amplitude and plays velocity-responsive filter sweeps.

1. A dedicated **Filter ADSR** (`FAttack`, `FDecay`, `FSustain`, `FRelease`) drives `Env → Cutoff` independently of the Amp envelope, with an interactive view in the Filter / Env UI and neutral backward-compatible defaults.
2. The SVF adds a **12 dB / 24 dB** slope selector (`FilterSlope`, cascaded 4-pole `24 dB/oct` stage) and a **Notch** mode (`FilterNotch`, keeping legacy `Off / LP / HP / BP` parameter values untouched).
3. **Vel → Cutoff** (`±6 oct`) opens or closes the filter cutoff per voice based on incoming note velocity.

### US11 — Sample Start modulation: Vel → Start and Random Start (P2)

A producer adds organic variation across repeated hits and ties note velocity to transient attack offset.

1. **Sample Offset**, **Vel → Start** and **Random Start** shift voice playback start inside the active `[Start, End]` region (and cleanly within non-sliced or gated slice bounds without reading outside the sample/region).

## Requirements

### Phase 1 (Core slicing, Stretch/Sync, MIDI clip, Persistence)

- **FR-001** Preserve one source and all of its audio channels. Represent cuts in source frames. Constrain generated and manually edited cuts to the active region, capped at 64 slices.
- **FR-002** Provide transient sensitivity, beat division, equal region count, manual editing, waveform zoom (in both classic and slice views), audition and undo. Reanalyses preserve user-placed or moved boundaries.
- **FR-003** Assign consecutive keys from an adjustable base note (MIDI 36 by default). Constrain the final note to MIDI 127. Slice notes select a region without transposing it. Sampler transpose and fine tune control its pitch.
- **FR-004** Trigger runs to the end of the slice. Gate honors note-off and the release envelope. An edit applies at the next trigger. Legacy playing modes retain their existing defaults and sound.
- **FR-005** Stretch separates pitch from duration. Sync additionally follows project tempo during sounding notes. A user can detect or enter the source BPM. Beat slicing and Sync need a positive source BPM. Reverse applies to the selected region.
- **FR-006** On a standalone Sampler track, generate a MIDI clip at the edit cursor. Use source BPM when known. Otherwise convert elapsed source time to beats with the project tempo map at insertion. A rack editor exposes slicing and audition, with normal rack MIDI routing.
- **FR-007** Persist settings for empty and loaded devices, projects, presets and clipboard/duplication, including within racks. Open legacy projects and presets with Repitch and legacy note semantics.
- **FR-008** Reject or ignore invalid and duplicate boundaries without altering the source. When the source is replaced, clear its cuts. Missing or empty audio disables slicing and audition. A sample with no detected attacks remains one region.
- **FR-009** Keep routine playback real-time safe. Document and measure note-on latency and cost for simultaneous notes. Changes to save state and playback need end-to-end regression tests.

### Phase 2 (Thru, Fades, Slice Loop, Voice Cap, Warp Modes & Markers, Drum Rack Export, Modulation)

- **FR-010** Add `Thru` to the slice playback policy (`Trigger` / `Gate` / `Thru`). In `Thru`, playback starts at the triggered slice start and runs through the remaining active window to `End` (releasing on note-off only if combined with Gate, or playing one-shot through `End` as Trigger does). Support configurable polyphonic `VoiceLimit` (`1–16` in `Repitch`, clamped to `1–4` in `Stretch`/`Sync`).
- **FR-011** Provide `Fade In` (`0–500 ms`) and `Fade Out` (`0–500 ms`) ramps applied to slice/one-shot boundaries on the audio thread without allocation, and `Slice Loop` (`Off` / `Fwd` / `Ping`) for sliced playback (honoring loop crossfade in `Repitch` and bounded loop restart in `Stretch`/`Sync`, gated by note-off).
- **FR-012** Support Warp algorithm selection (**Complex**, **Complex Pro**, **Beats**, **Tones**, **Texture**) and **Complex Pro Formants** (`0..100 %`, neutral 100 % / preserved or ±12 st shift) in `Stretch`/`Sync`, configuring spectral windows off the audio thread.
- **FR-013** Support up to 64 editable **Warp Markers** `(frame, beat)` in `SamplerProgram` when `Slice` is off in `Stretch`/`Sync`, mapping playback beats to source frames piecewise-linearly. Dropping an audio clip onto Sampler imports its source, tempo, and warp markers.
- **FR-014** Provide **Slice to Drum Rack** on a standalone Sampler track: create a `DrumRack` track with one Sampler pad per slice sharing the source buffer and slice bounds/playback settings, plus an ordered MIDI clip at the edit cursor, as one undoable sequence.
- **FR-015** Append automatable parameters (`Sampler::Param`, strictly append-only) for **LFO** (Rate, Sync, Shape, Retrigger, Pitch/Filter/Vol/Pan amounts), **Pitch Envelope** (Attack, Decay, Amount), **Filter Drive**, **Stereo Spread**, and **Pan Random**, surfaced in a **Mod** tab on the `700 × 260` card without moving existing controls or altering legacy presets.
- **FR-016** Maintain full backward compatibility with `SLC1` blobs and `30`-parameter presets/projects. All new program fields and warp markers use versioned `SLC2` state encoding with clean fallback to Phase 1 defaults.

### Phase 3 (Live Expression, Filter Depth & Start Modulation)

- **FR-017** Wire `dsp::Instrument::controller` and `noteExpression` with `dsp::GlobalExpr` / `dsp::VoiceExpr`: handle `kCtlPitchWheel` + configurable `BendRange` (`0..24 st`), `kCtlModWheel` (`CC1`) + `Wheel → LFO` (`0..100%`) + `Wheel → Cutoff` (`±6 oct`), all strictly append-only in `Sampler::Param` (`44+`) and exposed on a dedicated `WHEELS` strip on the Sampler card (`PerformWheel`, card width within `DESIGN.md` `260–940` range at `760 × 260`).
- **FR-018** Implement `handlesSustain()` (CC64 sustain hold across `Poly`/`Mono` with selectable `Pedal` enable switch), `Channel Pressure` / `Aftertouch`, and full MPE (`supportsMpe() == true`) mapping per-voice bend, slide (`ExprSlide` → Cutoff `±4 oct`), and pressure (`ExprPressure` → Cutoff `±4 oct` and Level `0..100%`).
- **FR-019** Add a dedicated Filter ADSR (`FAttack`, `FDecay`, `FSustain`, `FRelease`), `FilterSlope` (`12 dB` / `24 dB` cascade), `Notch` filter mode (preserving existing `0 / 1/3 / 2/3 / 1.0` `FilterType` values), and `Vel → Cutoff` (`±6 oct`).
- **FR-020** Add `Vel → Start` and `Random Start` sample offset parameters (`0..1`) shifting voice entry cleanly inside `[start, end]` bounds on `Repitch`, `Stretch` and `Sync`.

### Key Entities

- **Slice program (`SLC1` / `SLC2`)**: source-relative cuts (automatic or manual), trigger base (`firstNote`), slice policy (`Trigger` / `Gate` / `Thru`), voice limit, slice fades (`fadeIn`, `fadeOut`), slice loop mode, playback mode (`Repitch` / `Stretch` / `Sync`), source BPM, warp algorithm & formant setting, and optional warp markers `(frame, beat)`.
- **Slice**: the interval between consecutive active boundaries (or `[start, end]` in `Thru`).
- **Warp marker**: an anchor `(sourceFrame, beat)` mapping source time to musical beats in `Stretch` / `Sync`.
- **MIDI sequence**: ordered note triggers at original relative beats.

## Success Criteria

- **SC-001** A stereo break cut with each source can be played from MIDI and auditioned with correctly isolated left and right channels. Undo returns the cut map to its previous state.
- **SC-002** Root and octave stretch renders match in duration within one output block, with pitch within 20 cents of the expected pitch. A known tempo ramp or step produces the expected duration in beats within one block.
- **SC-003** A generated sequence has exactly one note per playable region, on its assigned key, at the expected beat. A project and preset round trip restore playback settings and boundaries.
- **SC-004** Existing Sampler presets render as before with default options. Measure cold note-on latency and callback duration at 48 kHz with small blocks and concurrent stereo voices.
- **SC-005** `Thru` plays continuously from slice `k` through the end of the active region; `Fade In` / `Fade Out` eliminate edge clicks and shape envelopes deterministically; `Slice Loop` sustains across `NoteOn` until `NoteOff`; `VoiceLimit` caps sounding voices accurately.
- **SC-006** Selecting `Complex Pro` preserves formants vs `Complex` under octave shift; non-uniform **Warp Markers** warp beat timing deterministically in `Sync`; dropping a warped clip imports its markers and tempo.
- **SC-007** **Slice to Drum Rack** produces a Drum Rack track with matching pad count, isolated slice audio per pad, and an ordered MIDI clip matching source beats.
- **SC-008** LFO, Pitch Envelope, Filter Drive, Stereo Spread, and Pan Random measurably modulate/process renders when non-zero, automate through plugin params, persist across project/preset/clone round-trips, and render zero diff on legacy `30`-param presets.
- **SC-009** Pitch Bend smoothly transposes sounding voices across `Repitch` / `Stretch` / `Sync` by exact `BendRange` semitones; `ModWheel` scales LFO depths via `Wheel → LFO` and sweeps filter cutoff via `Wheel → Cutoff`; legacy `44`-param state restores with neutral expression defaults.
- **SC-010** CC64 Sustain holds released notes until pedal release; MPE per-note pitch bend, slide and pressure modulate only their addressed voice without affecting concurrent voices.
- **SC-011** Dedicated Filter ADSR shapes filter cutoff independently of Amp ADSR sustain; `24 dB` slope doubles attenuation slope and `Notch` rejects center frequency cleanly; `Vel → Cutoff`, `Vel → Start` and `Random Start` modulate cutoff and entry frame deterministically within bounds.

## Assumptions

Single source sample per Sampler instance. Multi-sample keyzones remain in Mosaic and granular cloud synthesis remains in Grain.

## Nota Compliance Checklist

- [x] Existing stretch dependency and AGPL headers.
- [x] Real-time work uses prepared state and bounded memory. File work stays on the control side.
- [x] Pure C ABI and smoke verification for engine behavior.
- [x] Fixed-size device card (`700 × 260`) and localized copy.
- [x] Changelog, features catalogue, controller pages, shortcuts and user manual updates.
