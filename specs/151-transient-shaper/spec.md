# Feature Specification: Nota Transient — a built-in transient shaper

**Feature Branch**: `670-transient-shaper`

**Created**: 2026-12-24

**Status**: Draft

**Input**: User description: "Nota Transient, a built-in transient shaper audio effect (issue #670). Level-independent attack/sustain shaping with no threshold: Attack and Sustain amounts (±100 %), detected by a fast and a slow envelope follower so it behaves the same at any input level. Detector Speed and Release times. Focus Full / Low / High with a Split frequency to shape only the lows or highs. Sidechain key: source (this track or another track), key high-pass with 12/24 dB slope, Listen. Output: Clip (soft clipper after Gain), Dry/wet, Gain. Device card in S (260) and L (700) sizes per the agreed mockup. Zero latency, full automation, MIDI learn, factory presets, MCP read/set tools like the other devices."

[Issue #670](https://github.com/nota-daw/nota/issues/670) · milestone 0.66.1 (built-in devices and Modular)

**Mockup**: [`mockup.html`](mockup.html) — the L (700 × 260) card on its Shape and Key tabs and the S (260 × 260) card, in Studio Dark and Studio Light, punchier and softer settings, each Focus mode, Clip on and off, no input, and bypassed.

**Amended 2026-12-25** (manual test, T038): the user asked for an attack ramp control. Added
**Rise** and a **Lookahead** switch (FR-003, FR-007, FR-008, SC-005, SC-010, research R10).
The device stays zero-latency unless Lookahead is on.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

A new built-in audio effect, end to end: the `nota-instrument` skill's device checklist
(DSP, kind registration in engine and managed layers, card, presets, MCP) applies.

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md)
(§ Devices › Card layout: graph, tabs and output),
[`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Make a sound punchier or softer (Priority: P1)

A producer drops Nota Transient on a drum bus. Turning **Attack** up makes every hit
snap harder; turning **Sustain** down shortens the ring and the room after each hit.
Turning them the other way softens the hits and brings the tail up. There is no
threshold to set: the same settings do the same thing to a quiet take and a loud one.
**Gain**, **Clip** and **Dry/wet** finish the sound.

**Why this priority**: this is the device's whole job; without it nothing else matters.

**Independent Test**: insert the device on a drum loop, move Attack and Sustain, and
hear and measure the hits get louder or quieter relative to their tails, at two input
levels 20 dB apart.

**Acceptance Scenarios**:

1. **Given** a drum loop and the device at its defaults, **When** playback runs, **Then**
   the output equals the input (Attack 0 %, Sustain 0 %, Gain 0 dB, Clip off).
2. **Given** a drum loop, **When** Attack is raised to +50 %, **Then** the onset of each
   hit gets louder while the tail is unchanged.
3. **Given** a drum loop, **When** Sustain is lowered to −50 %, **Then** the tail after each
   hit gets quieter while the onset is unchanged.
4. **Given** the same settings, **When** the input is 20 dB quieter, **Then** the gain
   change on each hit is the same.
5. **Given** Attack +100 % pushes peaks above full scale, **When** Clip is switched on,
   **Then** the output never exceeds full scale and the peaks are rounded off softly.
6. **Given** any settings, **When** Dry/wet is at 0 %, **Then** the output equals the input.

---

### User Story 2 - See what the shaper is doing (Priority: P1)

While the loop plays, the L card's **Shape** graph scrolls the input and draws the gain
change over it, so the producer sees the boost on each onset and the cut in each tail.
The tab bar shows the gain change right now on the attack and on the sustain, and a
small box shows the largest boost and cut over the last second. Dragging up or down on
the graph near an onset sets Attack, in a tail sets Sustain. The S card keeps the graph
and the four main knobs (Attack, Sustain, Gain, Dry/wet).

**Why this priority**: a transient shaper is set by eye and ear together; every other
Nota effect shows its action, and the mockup was agreed on this view.

**Independent Test**: play a loop, compare the drawn gain change with the measured one,
drag on the graph and see Attack or Sustain follow.

**Acceptance Scenarios**:

1. **Given** playback with Attack +60 %, **When** the Shape tab is open, **Then** the graph
   shows the input and an orange gain line that rises on each onset, on a ±12 dB scale.
2. **Given** no input, **When** the card is open, **Then** the graph shows the one-line
   empty state "No input" and the read-outs show no change.
3. **Given** the Shape graph, **When** the user drags up near an onset, **Then** Attack
   increases and the change is undoable and automatable like a knob move.
4. **Given** the S card, **When** it is shown, **Then** it has the graph and the Attack,
   Sustain, Gain and Dry/wet knobs, and switching S ↔ L keeps every value.
5. **Given** the device is bypassed, **When** the card is shown, **Then** it keeps its
   layout and takes the unavailable look.

---

### User Story 3 - Shape only part of the sound (Priority: P2)

A mixer wants a snappier kick without harsher hi-hats. Setting **Focus** to **Low** with
**Split** at 150 Hz shapes only the lows and passes the highs untouched; **High** does the
opposite. On the **Key** tab, a high-pass on the detector (12 or 24 dB/oct) stops the
bass from triggering the shaper, **Listen** plays what the detector hears, and **Source**
can take the key from another track (shape a bass with the kick's hits).

**Why this priority**: it widens the device from "drum bus" to mixing tool, but the core
shaping works without it.

**Independent Test**: with Focus Low, put a loop through and check that content above
Split is unchanged; with a key high-pass at 200 Hz, check that a sub-bass note no longer
triggers gain change.

**Acceptance Scenarios**:

1. **Given** Focus Full, **When** the card is shown, **Then** Split is greyed out and has
   no effect.
2. **Given** Focus Low and Split 150 Hz, **When** the loop plays, **Then** content well above
   150 Hz passes unchanged and the summed output with Attack and Sustain at 0 % equals the
   input.
3. **Given** the Key tab, **When** the user drags the high-pass point, **Then** the key
   frequency follows and the spectrum shows its effect.
4. **Given** Listen on, **When** playback runs, **Then** the track plays the key signal as
   the detector hears it, until Listen is switched off.
5. **Given** Source set to another track, **When** that track's hits play, **Then** this
   track's gain follows them.

---

### User Story 4 - Start from a preset, recall, automate (Priority: P2)

A user opens the preset menu and picks **Punchy kick**, **Tight snare**, **Less room** or
**Soft pick**, then tweaks. Every control is automatable and MIDI-learnable, the project
reopens with the same sound, and an assistant can read and set the device through MCP
like the other built-in effects.

**Why this priority**: presets and recall are expected of every Nota device; MCP keeps
parity with the other effects.

**Independent Test**: load each preset, save and reopen the project, automate Attack
across a bar, MIDI-learn Sustain, read and set the device through MCP.

**Acceptance Scenarios**:

1. **Given** the preset menu, **When** it opens, **Then** it lists the factory presets and
   its arrows step through them.
2. **Given** a tweaked device, **When** the project is saved and reopened, **Then** every
   value, the tab, the card size and the key source come back.
3. **Given** an automation lane on Attack, **When** it plays, **Then** the shaping follows it
   without clicks.
4. **Given** the MCP tools, **When** an assistant reads the device, **Then** it gets every
   parameter with its value and unit, and a set changes the device as a knob move would.

### Edge Cases

- **Silence and noise floor**: in silence the device adds no gain change and does not pump
  low-level noise up between hits.
- **Sustained, unpercussive input** (a pad): little or no gain change; nothing flutters.
- **Extreme settings**: Attack +100 % with Clip off may exceed full scale; the card's
  output stays honest (no hidden limiting) and Clip is the user's tool for it.
- **Key source track deleted or muted**: the device falls back to its own input and the
  Source menu says so; a muted source gives no gain change.
- **Mono and stereo**: on a stereo track both channels get the same gain change, so the
  image does not move.
- **Automating Focus or Clip during playback**: no clicks or level jumps.
- **Sample-rate change or project reload during playback**: detector times stay correct in
  milliseconds; no burst on start.
- **Bypass on and off during playback**: no click; the detector starts fresh.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The device MUST be a built-in audio effect named **Nota Transient**, with the
  type tag "Transient shaper", insertable on audio, instrument, group and return tracks
  and inside racks like the other built-in effects.
- **FR-002**: The device MUST shape level-independently, with no threshold: **Attack**
  (−100 % to +100 %, default 0 %) changes the level of onsets, **Sustain** (−100 % to
  +100 %, default 0 %) changes the level of what follows them, both measured by a fast and
  a slow envelope follower so the same setting gives the same gain change at any input
  level.
- **FR-003**: The detector MUST offer **Speed** (how quickly an onset is caught, in ms),
  **Release** (how long a sustain is measured, in ms), **Rise** (0–20 ms, default 0: how
  long the attack boost or cut takes to come in; 0 is instant) and a **Lookahead** switch
  (off by default; see FR-007).
- **FR-004**: **Focus** MUST offer Full / Low / High. Low and High split the signal at
  **Split** (Hz) and shape only that band; the other band passes unchanged. With Attack
  and Sustain at 0 %, every Focus setting MUST return the input.
- **FR-005**: The **Key** MUST offer **Source** (this track, or another track the way the
  Compressor's sidechain does), a **High-pass** on the detector with a 12 or 24 dB/oct
  **Slope**, and **Listen**, which plays the key signal instead of the output.
- **FR-006**: The output MUST offer **Gain** (±dB, after the shaping), **Clip** (a soft
  clipper after Gain that keeps the output at or below full scale) and **Dry/wet**
  (0–100 %, default 100 %).
- **FR-007**: The device MUST add no latency while Lookahead is off. With Lookahead on it
  MUST delay the sound by a fixed 20 ms, report that as its latency so delay compensation
  keeps it in time with the other tracks, and start the attack boost or cut early by the
  Rise time (at most 20 ms), so the ramp is in when the hit lands. Sustain keeps its timing.
- **FR-008**: The L card (700 × 260) MUST follow the mockup and DESIGN.md's card layout:
  a centre panel with **Shape** and **Key** tabs; on Shape, the graph of the input with the
  gain change over it, Attack and Sustain knobs beside it, the live gain change in the tab
  bar, and a right panel with Detector (Speed, Rise, Release, and a Lookahead switch
  whose tooltip says exactly what it does), Focus, Split and the most
  boost / most cut read-out; on Key, the key spectrum with a draggable high-pass point and
  a right panel with Source, High-pass, Slope and Listen; Clip, Dry/wet and Gain at the
  bottom of the right panel on both tabs.
- **FR-009**: The S card (260 × 260) MUST show the Shape graph and the Attack, Sustain,
  Gain and Dry/wet knobs.
- **FR-010**: Dragging vertically on the Shape graph MUST set Attack near an onset and
  Sustain in a tail, say so in its tooltip, and behave like the knob (undo, automation,
  ⌥-click to type, MIDI learn).
- **FR-011**: Every parameter MUST be automatable, MIDI-learnable, saved in the project
  and in user presets, and restored on load, duplicate and undo. Lookahead is the one
  exception: it changes the latency, so like the Dynamic EQ's it is a setup switch, kept out
  of automation, modulation and MIDI Learn (still saved in the project and in presets).
- **FR-012**: The device MUST ship factory presets including Punchy kick, Tight snare,
  Less room and Soft pick, at least 16 in all.
- **FR-013**: MCP MUST offer read and set tools for the device that return and accept
  every parameter with its unit, like the other built-in effects.
- **FR-014**: FEATURES.md and the CHANGELOG `[Unreleased]` section MUST describe the new
  device.

### Key Entities

- **Nota Transient instance**: one insert; owns Attack, Sustain, Speed, Release, Focus,
  Split, key Source, key High-pass, Slope, Listen, Gain, Clip and Dry/wet, plus the card's
  size and open tab. Detector state, the graph history and the read-outs are transient.
- **Factory preset**: a named set of those parameters, read-only, shown in the preset menu.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On a test loop of identical hits, Attack +50 % raises each hit's peak by at
  least 3 dB while the level 200 ms after the onset changes by less than 0.5 dB; Sustain
  −50 % lowers that tail level by at least 3 dB while the peak changes by less than 0.5 dB.
- **SC-002**: The same settings on the loop at two input levels 20 dB apart give gain
  changes within 0.5 dB of each other.
- **SC-003**: At default settings, at Dry/wet 0 %, and in every Focus mode with Attack and
  Sustain at 0 %, the output matches the input within 0.1 dB at every frequency.
- **SC-004**: With Clip on and Attack +100 % on a loop peaking at −1 dBFS, no output sample
  exceeds full scale.
- **SC-005**: With Lookahead off the device reports zero latency in every setting; with it
  on it reports 20 ms (rounded to samples) and, at Attack and Sustain 0 %, returns the input
  delayed by exactly that. Either way a loop through it
  stays sample-aligned with the same loop on a track without it.
- **SC-006**: With Focus Low at 150 Hz and Attack +100 %, content above 1 kHz changes by
  less than 0.5 dB.
- **SC-007**: A key high-pass at 200 Hz stops a 50 Hz tone burst from producing more than
  0.5 dB of gain change.
- **SC-008**: Every factory preset loads, every parameter survives a save and reload, and
  the MCP read returns every parameter the card shows.
- **SC-009**: Both card sizes show every value in Studio Dark and Studio Light without
  clipping or overlap, and the design guard tests pass.
- **SC-010**: Rise 0 ms gives the same output as before Rise existed. On a loop of hits,
  Rise 10 ms moves the peak of the attack boost later than Rise 0 ms while still raising
  each hit. With Lookahead on and Rise 10 ms, the attack boost is at least 90 % in on the
  hit's first sample (after the 20 ms delay), where with Lookahead off it has barely started.

## Assumptions

- The agreed mockup is the layout; DESIGN.md § Devices › Card layout governs anything the
  mockup leaves open.
- Ranges, decided in the plan within these bounds: Speed about 1–50 ms, Release about
  20 ms – 1 s, Split about 60 Hz – 8 kHz, key High-pass 20 Hz (off) – 2 kHz, Gain ±18 dB;
  Attack and Sustain at ±100 % reach roughly ±18–24 dB of gain change on a strong hit.
- One detector for both channels (stereo-linked), so the image stays put.
- Key from another track reuses the existing sidechain routing the Compressor uses; no new
  routing model.
- The Focus split is zero-latency (no linear-phase crossover), in keeping with FR-007.
- No new third-party dependency; the DSP is written in-tree.
- Out of scope: a separate "pump" or hold control, per-band settings for both bands at
  once, look-ahead, mid/side processing.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
