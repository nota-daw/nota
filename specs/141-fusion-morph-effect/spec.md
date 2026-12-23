# Feature Specification: Nota Fusion — real-time morphing audio effect

**Feature Branch**: `141-fusion-morph-effect`

**Created**: 2026-12-18

**Status**: Draft

**Input**: User description: "Plan Nota Fusion (nota-daw/nota#1340): a morphing audio effect.
Two sounds — the track the effect sits on and a second sound (a sidechain track or a sound
built from an audio file) — become a true hybrid that the user moves through continuously.
Full first version: the morph core with several algorithms, transient keep, formant shift,
the file-driven second source, a four-channel mixer, reverb and limiter."

**Current work** · [DSP quality revision](#dsp-quality-revision) for [#1340](https://github.com/nota-daw/nota/issues/1340), planned on `feat/nota-fusion`. See the [implementation plan](plan.md#dsp-quality-plan) and [open work](tasks.md#dsp-quality-tasks).

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

The main area is the engine: a new built-in audio effect kind (DSP + kind registration),
plus its device card, browser / palette entry, controller pages and factory presets. It
reuses the sidechain source mechanism Nota Compressor and Nota Vocoder already have (another
track, pre / post tap) and the audio-file loading path an effect already uses (Nota Chamber
impulse responses); no new routing model.

**Design reference**: to be drawn in the plan phase as `design/fusion/index.html` (the card
at true size, L and S, in all four colour themes), following the `nota-design` skill.

**Background & detailed DSP architecture**: [`algorithm-notes.md`](algorithm-notes.md) (candidate overview) and [`algorithms-dsp.md`](algorithms-dsp.md) (authoritative mathematical DSP specification for all **15 morph algorithms**: Spectral SMS, Weave, Braid, Pulse, Shape Smooth/Crisp, Harmonic, Resonate, Clear, Lattice LSF, Fracture, Voice, Convolve, Mosaic, and Transplant).

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md), [`specs/028-vocoder-effect/`](../028-vocoder-effect/spec.md)
(the closest existing two-input effect).

## Clarifications

### DSP quality revision

**20 December 2026 · Planned**. A sound designer should be able to sweep through a hybrid,
audition another algorithm during a held note and return to the original source without
compensating for level, losing an attack or hearing a gap.

This revision follows the 19 December AUX-only decision and covers US1–US4. Keep kind 29,
15 algorithms, 39 parameter slots, saved defaults, two directional outputs, three mixer
channels and the existing steady-state latencies. References to the earlier file source,
fourth channel and reverb describe the original scope of #1340. File-only acceptance and
SC-006 are outside this revision. Their original status is unchanged.

**Observed at `f7e43f0f`** · These measurements describe the baseline before any fixes.
See [test conditions and interpretation](research.md#dsp-audit) and the [validation procedure](quickstart.md#dsp-quality-checks).

| Story | What the user can encounter | Acceptance |
|---|---|---|
| US1 | Harmonic closely followed a plain mix on three pairs. Listeners still need to judge whether it produces one hybrid sound. | SC-001 |
| US1 | Moving from 0 to 2% cost both Shape modes 10.2 LU on the melody pair. At 94% Resonate was 19.6 LU louder than its adjacent corner. | SC-010, SC-013 |
| US2 | Crossing 50% in Clear changed the waveform sharply. Resonate exceeded the 100 ms input step limit by up to 7.2%. | SC-003, SC-016 |
| US3 | Spectral → Weave interrupted a sustained corner tone for about 35 ms despite identical latency. | SC-007, SC-014 |
| US3 | Braid's single-sideband branch had 1.12° phase separation at 1 kHz. The current sum-tone check also passes ordinary ring modulation. | SC-015 |
| US3 | Mosaic stored 2.5 s of audio but replaced the entire search index every 128 ms at 48 kHz. | SC-017 |
| US3 | At Morph and Tilt 50%, Convolve's two directions differed by about −145 dB relative to the first. Moving X-fade mostly changed gain. | SC-018 |
| US3 | Fracture's reverse direction can miss grid events. Transplant requests phase locking without first identifying peaks. Both findings need targeted audio tests. | SC-020, SC-021 |
| US4 | On one drum loop, enabling Transient keep in Pulse reduced attack-to-body contrast by 2.7 dB. Check timing, punch and consonant clarity on more material. | FR-014, FR-016, US4 scenario 1 |
| US4 | Weave and Lattice intentionally keep the guide vowel at 50%. The existing 75% check permits energy between two stationary peaks. Voice reached 311.1 Hz only at full Pitch. | SC-011, SC-012 |
| US4 | With transient processing off, Mosaic ignored a +12 st formant shift. Resonate scales mode frequencies directly, risking retuning. | FR-017, SC-019 |

**Listening evidence** · On one published voice/pad pair, some renders approached the
average spectral balance of MORPH 2 Classic. The commercial settings and processing chain
are unknown. SC-001 still needs listeners. A commercial preference comparison is separate
from deciding whether the listener hears one sound or two.

### Session 2026-12-19 — Professional DSP & 15-algorithm upgrade

- **Upgraded shared DSP core**: true mathematical endpoint convergence ($T(0) = \text{id}$ with minimal `2 %` edge snap instead of `8 %` dry cross-fade), 1D Optimal Transport **Envelope Glide** formant warping, F0-adaptive iterative True Envelope with convergence check, 5-frame HPR separation + Röbel transient phase reset, and temporally smoothed energy control.
- **Upgraded existing 11 algorithms**: SMS mass-splitting log-frequency OT + 5-bin window-kernel resynthesis (`Spectral`); frame-level voicing (`Weave`); time-domain 2× oversampled band-split Ring/Hilbert SSB (`Braid`); noise-floor-gated flux + phase reset (`Pulse`); zero-latency 16/32/48-band complex 2-stage Gammatone analytic bank with control-rate log gains (`Shape Smooth`/`Crisp`, Resolution selects band count at 0 latency); composite-basin T=6 temporally smoothed winner + true excess bleed (`Harmonic`); cent-tracked birth/death 48-mode bank + whitened excitation + stereo spread (`Resonate`); phase-vocoder IPL + shaped noise substitution + ERB loudness compensation (`Clear`); frequency-warped LPC + LSF geodesic interpolation + bidirectional formant Q (`Lattice`); IPL blur-freeze + deterministic evolving hash + transport beat-grid sync (`Fracture`).
- **4 new sound-design algorithms** (total **15 algorithms**, preserving the **39 stable parameters** by reusing the two contextual algorithm knobs with contextual UI labels):
  12. **Voice** — WORLD/STRAIGHT-class F0 + Envelope Glide + aperiodicity morph (`Pitch` / `Breath`).
  13. **Convolve** — Zero-padded 2N linear cross-convolution (`Smear` / `Tilt`).
  14. **Mosaic** — Live concatenative grain-matcher on a rolling 2.5 s AUX buffer (`Grain` / `Inertia`).
  15. **Transplant** — Decoupled spectral magnitude and phase morph (`Smooth` / `Gamma`).
- **Objective morph quality criteria** added (`SC-010`…`SC-013`): endpoint continuity near edges, monotonic log-spectral progression across `m`, formant-glide trajectory tracking on vowel pairs, and transient pre-echo containment.

### Session 2026-12-19 — AUX-only Morph 2 simplification

- **Scope simplified toward Zynaptiq MORPH 2 SC**: removed the built-in File source / concatenative slicer and the built-in FDN reverb. Nota Fusion focuses exclusively on real-time morphing between the track audio (**Input A**) and a routed sidechain track/part (**AUX**), with **39 stable parameters** (down from 79).
- **UI layout**: symmetrical three-column `700 × 260` card following Nota's style guide (`DESIGN.md`):
  - **Left column**: `AUX` sidechain source picker + `Pre`/`Post` tap, `A` and `AUX` input trim gain bars, `Algorithm` menu (15 algorithms) + `Resolution` selector, and `Processing` with standard Nota gauge knobs (contextual algorithm knobs + `Formant` on/off and shift).
  - **Centre column**: tabbed (`Morph` · `Transients` · `Filters`). The default `Morph` tab is the full-bleed 2D Morph/X-fade pad featuring the live top `Morph · X-fade` readout, symmetric hourglass vertical fade bars, `AUX`/`A` corner labels, `X-fade`/`Morph` axes, and a crosshair target reticle. `Transients` holds the live formant contour, transient keep/mode/shift controls, and `Amount`/`Length`/`Sensitivity` knobs. `Filters` holds per-channel `Low cut`/`High cut` knobs for `Morph`, `Input A`, and `AUX`.
  - **Right column**: `Levels` (`Morph`, `Input A`, `AUX` faders with `M`/`S` chips, plus `A`/`AUX`/`Out` meters), `Limiter` toggle + limiting indicator in the header, and `Output` (`Dry/wet` 44 + `Output` 34) docked at the bottom (no reverb).

### Session 2026-12-18

- The first audition found two recognisable layers in the middle of the pad. For US1 and
  US3 the primary outcome is a single new sound. Check that the default Spectral midpoint
  moves two isolated stationary tones to one intermediate pitch, with both originals
  suppressed. Use speech and sustained instruments, and drums and resonant sounds, for
  matched-level listening against the original implementation and a plain mix (SC-001).

- Q: How much goes into the first version? → A: **The full set** — the morph core with
  several algorithms, transient keep, formant shift, the file-driven second source, the
  four-channel mixer, reverb and limiter. Each part is still a separately testable story
  below, so the work can land in slices.
- Q: How closely should the pad, controls and algorithms follow established morphing tools?
  → A: **As closely as possible — and pushed further for modern sound design & glitch.** The pad has four corners that each play one source
  unaltered (bottom-left A, top-left B, bottom-right B, top-right A); vertical is Morph,
  horizontal cross-fades the two directional morphs. The algorithm list covers the full
  range of morph families (**eleven algorithms** — the nine core Zynaptiq-class families plus **Lattice** all-pole LPC/LAR vocal-tract morphing and **Fracture** flux-triggered spectral-atom micro-freeze glitch morphing — plus a Resolution choice that gives the
  low-latency variants), each algorithm has its own two fine-tuning controls, and the
  transient, formant, file-source and mixer sections expose their full control sets
  (FR-006 … FR-028). See [`algorithms-dsp.md`](algorithms-dsp.md) for the exact DSP mathematics.

## Glossary

- **Input A** — the audio of the track Fusion sits on (after the devices before it).
- **Input B** — the second sound: a **sidechain** track, or the **File source** (below).
- **Morph** — how far the transformation has gone: at one end the hybrid is built around A,
  at the other around B.
- **Direction** — the balance between the two transformations Fusion always runs side by
  side: **A → B** (A taking on B's character) and **B → A** (B taking on A's character).
  The two sound different even at the same Morph.
- **Morph pad** — the X · Y pad: vertical = Morph, horizontal = Direction. Its four corners
  are labelled with the source heard there unaltered:

  ```text
   B ┌───────────────┐ A      top    = Morph 100 %
     │ A → B   B → A │
   A └───────────────┘ B      bottom = Morph 0 %
     left = A → B      right = B → A
  ```

  The left edge is the A → B transformation (A at the bottom becoming B at the top), the
  right edge is B → A (B at the bottom becoming A at the top); moving horizontally
  cross-fades between the two. Along the bottom edge the pad is therefore a plain
  A ↔ B cross-fade, and everything above it is a hybrid.
- **File source** — Fusion's built-in second source: it plays slices of a loaded audio file,
  re-ordered to follow a feature of Input A.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Morph the track into another track (Priority: P1)

A sound designer has a voice on one track and a cello on another. They drop Nota Fusion on
the voice, set Source B = Sidechain and pick the cello track. Dragging the pad's dot from the
bottom to the top, the voice turns into a voice-shaped cello and then a cello that still
carries the voice's articulation. Halfway there is a single new sound — not two sounds heard
at once.

**Why this priority**: This is the effect. Everything else refines it.

**Independent Test** · Put Fusion on a voice track with a sustained instrument as AUX.
With the default algorithm at Direction 0%, sweep Morph from 0 to 1. Compare the midpoint
with a plain 50 / 50 mix of the two tracks. Fusion should sound like one hybrid source.

**Acceptance Scenarios**:

1. **Given** Fusion on a track with no Input B, **When** playing, **Then** the track is heard
   unchanged (pass-through, unity level) and the card shows that B is missing.
2. **Given** Source B = Sidechain with a track picked, **When** the user moves the pad,
   **Then** the output changes continuously and without clicks, zipper noise or level jumps
   greater than 3 dB between neighbouring pad positions.
3. **Given** the dot on any of the four corners, **When** playing, **Then** the output is the
   source that corner is labelled with, unaltered (bottom-left and top-right = A, top-left
   and bottom-right = B), apart from Formant shift when it is on.
4. **Given** the same Morph, **When** the user moves Direction from A → B to B → A, **Then**
   the timbre and rhythm of the hybrid audibly change (the two directions are distinct).
5. **Given** the source picker, **When** opened, **Then** it lists every other track and
   return with its colour, a Pre / Post tap choice and **None**, exactly like Nota Vocoder's
   carrier picker; this track and its parent groups are not listed.
6. **Given** the sidechain track is muted with a Pre tap, **When** playing, **Then** Fusion
   still receives B.
7. **Given** Input B is silent while A plays, **When** playing, **Then** Fusion's output does
   not fall silent unexpectedly: it tends towards A, and the card's B meter shows no signal.

---

### User Story 2 - Automate a transformation over time (Priority: P1)

A film-audio editor needs a creature's growl to turn into a lion's roar over four bars. They
draw automation for Morph (and Direction) in the arrangement; on playback, freeze and export
the transition happens exactly as drawn.

**Why this priority**: Most real uses are a movement from one sound to another over time.

**Independent Test**: Automate Morph 0 → 1 over 4 bars, play, then export: the exported file
matches the live playback (same timing of the transition, no clicks at automation points).

**Acceptance Scenarios**:

1. **Given** Morph and Direction lanes, **When** playing, **Then** the pad dot follows the
   automation live and the sound follows it smoothly.
2. **Given** the same project, **When** played live, frozen and exported, **Then** the three
   outputs are the same (within the tolerance the smoke test uses for other effects).
3. **Given** a project rendered at two different host block sizes, **When** compared, **Then**
   the outputs are identical.
4. **Given** any Fusion parameter, **When** the user opens the automation menu, **Then** it is
   listed by its name, grouped by section; editor-only state (card size, tab) is not.

---

### User Story 3 - Choose the character of the morph (Priority: P2)

The user tries different algorithms for different material: an all-round spectral morph for
pads, a "talking" interlaced cross-synthesis for voice-on-synth (clean or rough), a tight one
for drums, two zero-latency ones for live playing, a harmonic one that keeps the loudest
harmonics of both sounds (with some of each original bleeding through) for musical mash-ups,
a resonant one that rings like a room of tuned strings, and a clean high-resolution one for
detailed full-band material. They then refine with each algorithm's two fine-tuning knobs.

**Why this priority**: One algorithm sounds one way; the choice is what makes the effect
cover vocals, drums, SFX and textures.

**Independent Test**: Same A, B and pad position; switch through every algorithm — each
produces an audible, finite, non-silent hybrid with a distinct character; switching is
click-free.

**Acceptance Scenarios**:

1. **Given** the algorithm selector, **When** opened, **Then** it lists the fifteen algorithms
   of FR-010 with a one-line description each, and the two fine-tuning knobs under the pad
   relabel to the selected algorithm's controls (FR-012).
2. **Given** any algorithm, **When** switching to another during playback, **Then** the switch
   preserves the held sound through the cross-fade and the reported latency updates (FR-040).
3. **Given** a spectral algorithm, **When** the user changes **Resolution** (Fast / Balanced /
   Fine), **Then** Fast reacts more tightly to attacks with less latency and Fine resolves
   pitch and harmonics more cleanly with more latency.
4. **Given** **Shape Smooth** or **Shape Crisp**, **When** playing, **Then** Fusion reports
   zero latency; Crisp gives sharper attacks than Smooth, and **Crest** emphasises peaks.
5. **Given** the **Harmonic** algorithm, **When** **Bleed** is raised, **Then** more of each
   original input passes into the hybrid; **Bleed release** sets how long it lingers.
6. **Given** the **Resonate** algorithm, **When** **Ring** is raised, **Then** the hybrid gains
   a longer, reverberant resonant tail.
7. **Given** **Detail** at minimum, **When** playing, **Then** the hybrid keeps only the broad
   shape of the sounds (at the very minimum, Spectral turns into a clean amplitude
   modulation of one sound by the other); at maximum it carries their fine detail.
8. **Given** **Gamma** at maximum, **When** A or B gets louder, **Then** the hybrid follows
   those dynamics fully; lowering it evens out the components' dynamics, so a much quieter
   input is still well represented.

---

### User Story 4 - Keep the attacks and shift the formants (Priority: P2)

Morphing smears drum hits and consonants. The user turns on **Transient keep**: the attacks of
A and B are taken out before the morph and added back on top, so the hybrid stays punchy and
intelligible. They then shift the hybrid's formants down 7 semitones to make the creature
sound bigger, while keeping the attacks' original colour.

**Why this priority**: Makes the effect usable on rhythmic and spoken material; formant shift
is the main "size" control for creature and character work.

**Independent Test**: Drum loop as A, a pad as B, Morph 0.5. Transient keep off vs on: with it
on the hits are clearly audible again. Formant shift −12 / +12 makes the hybrid sound bigger /
smaller without changing its pitch.

**Acceptance Scenarios**:

1. **Given** Transient keep on, **When** playing percussive material, **Then** the attacks of
   A and B are heard on top of the morph, their A / B balance following the pad.
2. **Given** Transient keep, **When** the user switches the mode **Punch** (sharp hits,
   better perceived dynamics) ↔ **Fine** (smaller events further inside long sounds, long
   textures and dense mixes), **Then** the extracted events change accordingly.
3. **Given** **Length**, **When** raised, **Then** longer portions of each attack are kept.
4. **Given** **Amount** from 0 to 200 %, **When** raised past 100 %, **Then** the attacks are
   boosted above their original level.
5. **Given** Formant shift on, **When** set from −24 to +24 semitones, **Then** the hybrid's
   perceived size changes while its pitch does not; 0 sounds the same as Formant shift off.
6. **Given** **Shift transients** off, **When** formants are shifted, **Then** the kept attacks
   keep their original colour; on, they are shifted with the rest.

---

### User Story 5 - Morph with a sound built from an audio file (Priority: P2)

There is no second track: the user loads a recording of breaking glass into Fusion's **File
source**. In **Level** mode, Fusion plays the quieter and louder glass fragments following the
loudness of the voice on Input A — the glass "speaks" with the voice's dynamics. They set Source
B = File source and morph the voice with its own glass double. In **1/16** slice size the
fragments land on the project's tempo grid.

**Why this priority**: Makes Fusion self-contained (no sidechain routing) and adds a creative
second source no other Nota device offers.

**Independent Test**: Load a file with clearly different quiet, loud, dark and bright parts.
In each mode, play a voice on A and listen: Loop simply repeats the chosen range; Level,
Peak and Brightness pick fragments that follow the voice's loudness, peaks and brightness.

**Acceptance Scenarios**:

1. **Given** the File source, **When** the user drops an audio file on the card or picks one
   from the browser, **Then** it loads without stopping playback, the card shows its waveform
   with slice marks, and the analysis finishes within the time of SC-006.
2. **Given** mode **Loop**, **When** playing, **Then** the selected range of the file loops
   continuously, regardless of Input A.
3. **Given** mode **Level**, **Peak** or **Brightness**, **When** Input A plays, **Then**
   Fusion plays the file's slices whose average level, peak level or spectral brightness best
   matches A's at that moment.
4. **Given** mode **Zones**, **When** the user sets up to three zones, each mapping a range
   of Input A's feature to a range of the file's slices (sorted by a chosen feature), **Then**
   Input A within a zone's range plays slices from that zone's range; zones can be muted.
5. **Given** **Slice size** (Min, Short, Medium, Long, Max, 1/16), **When** set to 1/16,
   **Then** slices are cut by the file's tempo and triggered on the host's 16th-note grid; the
   file's tempo comes from its metadata, a value the user types, or (failing both) the
   assumption that the file is an evenly cut loop of 1, 2, 4 or 8 bars.
6. **Given** **Inertia**, **Slice fade**, **Skip silence** and **Trigger threshold**, **When**
   adjusted, **Then** respectively: slice choice changes less often, slice joins are softer,
   silent slices are never chosen, and quiet input below the threshold holds the current slice
   instead of picking new ones.
7. **Given** **Spectral range** (Wide, Speech, Full), **When** set in Brightness mode, **Then**
   brightness is measured over that frequency range (Full = 0–20 kHz).
8. **Given** a project with a loaded file, **When** saved and reopened (also on another machine
   after the project was collected), **Then** the file and every File source setting come back;
   **When** the file is missing, **Then** the card says so, offers to locate it, and Fusion
   behaves as if no file were loaded.

---

### User Story 6 - Mix the result (Priority: P3)

The user wants the low end of the original voice, the morphed mids and highs, a touch of the
raw file and a little room. In the **Mixer** they set the levels of the four channels — Morph,
Input A, Input B, File source — cut the Morph channel's lows and the Input A channel's highs,
solo channels to check them, add reverb and turn on the limiter to keep the hybrid's peaks
safe.

**Why this priority**: Polishing; Fusion is already useful without it (Morph channel only).

**Independent Test**: Set each channel's level, mute, solo, low cut and high cut in turn and
confirm the output changes as described; drive the input hot with the limiter on and confirm
no output sample exceeds the limiter ceiling.

**Acceptance Scenarios**:

1. **Given** the defaults, **When** Input B is present, **Then** only the Morph channel is
   heard (the other three at −∞ dB).
2. **Given** a channel's solo, **When** on, **Then** only soloed channels are heard; mute
   silences a channel; both are click-free.
3. **Given** a channel's **Low cut** / **High cut**, **When** moved, **Then** that channel's
   frequency range narrows accordingly; the other channels are unaffected.
4. **Given** **Reverb** Mix / Size / Damping, **When** adjusted, **Then** a reverb is applied to
   the mixed signal; Mix 0 leaves it dry.
5. **Given** **Limiter** on, **When** the mixed signal would exceed the ceiling, **Then** the
   output is held at or below the ceiling with a soft knee, and a "limiting" light shows.
6. **Given** **Output** gain and **Dry/wet**, **When** adjusted, **Then** they scale the final
   signal and blend it with the unprocessed track, in line with other Nota effects.

---

### User Story 7 - Find and recall sounds quickly (Priority: P3)

A producer browses Fusion's factory presets (voice to instrument, drum textures, creature,
talking pad, glass speech from file, resonant wash…), switches the card between its large
and small size, and drives Morph from a hardware controller knob.

**Why this priority**: Discoverability and workflow, consistent with every other Nota
device.

**Independent Test**: Add Fusion from the browser, the command palette (search "morph"), and
by drag and drop; apply each factory preset; flip L ↔ S; turn the controller's first knob.

**Acceptance Scenarios**:

1. **Given** the browser or palette, **When** searching "fusion", "morph", "hybrid" or
   "cross-synthesis", **Then** Nota Fusion is found under the audio effects.
2. **Given** a factory preset, **When** applied, **Then** all sound parameters change and the
   preset name shows in both card sizes; the loaded file of a File-source preset is a bundled
   factory sample.
3. **Given** the card's S size, **When** shown, **Then** it holds the pad plus Morph, Direction,
   algorithm and Dry/wet; L holds everything, in tabs.
4. **Given** a hardware controller, **When** Fusion is selected, **Then** its first page maps
   Morph, Direction and the main algorithm controls.

---

### Edge Cases

- **No Input B** (no sidechain picked, sidechain track deleted, File source empty or missing
  file): Fusion passes A through unchanged at unity level and says why on the card.
- **Input A silent, B playing**: the hybrid tends towards silence (Fusion is an effect on A);
  the Input B and File source mixer channels can still be heard if raised.
- **Both inputs silent**: output is silent; with no reverb or limiter tail left Fusion may
  sleep, and wakes without a click when either input returns.
- **Mono and stereo**: mono A or B is accepted; stereo is morphed per channel so the stereo
  image of A survives; a mono B under a stereo A does not collapse A to mono.
- **Sample rates**: 44.1, 48, 88.2, 96 and 192 kHz all work; character and timing of each
  algorithm do not change with the sample rate (only within its resolution).
- **Changing algorithm or resolution while playing** — A sustained sound survives equal and
  unequal latency changes, including rapid reselection. The last choice takes effect and
  compensated alignment returns to the selected latency. With both inputs silent and
  tails drained, switching emits no audio.
- **Moving around a boundary** — Test either edge and tiny reversals across the centre,
  with correlated and wide stereo inputs. Preserve exact corners and the bottom cross-fade.
- **Short or overwritten Mosaic history** — Only recorded audio is eligible. A new grain
  written into an old location must not inherit the previous grain's selection preference.
- **The sidechain track is later in the graph / in a feedback loop**: handled by the existing
  sidechain rules (the picker does not offer tracks that would create a loop).
- **Very short or very long file**: files shorter than one slice play as one slice; files up
  to 10 minutes load; longer files are refused with a message.
- **File at another sample rate or format**: any format Nota's audio import reads is accepted
  and converted to the project rate.
- **Tempo changes** while in 1/16 mode: slices follow the host tempo live.
- **Extreme settings** (Detail max, Formant ±24, Amount 200 %, Ring max): output stays finite,
  without NaN, runaway feedback or DC; the limiter (when on) holds the ceiling.
- **Rack / duplicate / copy-paste**: Fusion works inside an Effect Rack, duplicates with its
  file and all settings, and pastes to another track (where the sidechain choice is kept if
  the source track still qualifies, otherwise cleared).
- **Offline / faster-than-real-time export**: same result as live (no dependency on wall
  clock or block size).

## Requirements *(mandatory)*

### Functional Requirements

**Device and inputs**

- **FR-001**: Nota MUST offer **Nota Fusion**, a new built-in audio effect that can be inserted
  on any audio, instrument, group or return track and inside an Effect Rack.
- **FR-002**: Input A MUST be the signal of the track at Fusion's position in the chain.
- **FR-003**: **Source B** MUST offer **None** (default), **Sidechain** and **File source**.
  Sidechain MUST reuse the existing sidechain source picker (another track or return, Pre /
  Post tap). Fusion MUST provide **A gain** and **B gain** (input levels into the morph,
  −24 … +24 dB, default 0 dB) with an input level meter each, separate from the mixer's
  channel levels.
- **FR-004**: With no usable Input B, Fusion MUST pass Input A through unchanged at unity gain
  and show the reason on the card.
- **FR-005**: Fusion MUST show live level meters for Input A, Input B and the output.

**Morph**

- **FR-006**: Fusion MUST run both directional transformations (A → B and B → A) at the same
  time and MUST provide **Morph** (0–100 %, how far each transformation goes; default 50 %)
  and **Direction** (0 % = A → B … 100 % = B → A, an equal-power cross-fade between the two
  results; default 0 %) as continuous parameters.
- **FR-007**: Morph and Direction MUST be editable on the **Morph pad** (drag the dot;
  vertical = Morph, horizontal = Direction; Shift-drag for fine moves; double-click resets
  to the defaults; clicking a corner label jumps the dot to that corner) and by their own
  value controls, and MUST be automatable and smoothed so that automation, controller and
  mouse moves never click or zipper.
- **FR-008**: The pad MUST label its corners A / B as in the Glossary, show both values while
  hovering or dragging, show the dot moving live during automation playback, and draw a
  short trail of recent positions.
- **FR-009**: Each corner of the pad MUST play its labelled source unaltered (apart from
  Formant shift); the bottom edge MUST be a plain equal-power cross-fade of A and B.

**Algorithms**

- **FR-010**: Fusion MUST offer these fifteen morph algorithms, each with a distinct character (mathematical specification in [`algorithms-dsp.md`](algorithms-dsp.md)):
  1. **Spectral** (default) — SMS sinusoidal + noise morph with mass-splitting log-frequency 1D Optimal Transport, 5-bin window-kernel resynthesis, and Envelope Glide; smooth pitch and formant glides for tonal, vocal and chordal material.
  2. **Weave** — Envelope-Glide + True-Envelope whitened complex-domain interlacing with frame-level voicing sibilant preservation; strongest for voice-on-synth and vocal-bass morphs.
  3. **Braid** — Time-domain 2× oversampled band-split Ring/Hilbert-SSB cross-modulation plus clustered complex spectral interleaving and upward grit; gritty, metallic and glitch-forward.
  4. **Pulse** — Short-window perceptual ERB-band log-magnitude morph with noise-floor-gated flux and transient phase reset; tight timing for drums and plucks.
  5. **Shape Smooth** — Zero latency; 16/32/48-band complex 2-stage Gammatone analytic bank with ripple-free envelopes and smooth inter-band diffusion.
  6. **Shape Crisp** — The same zero-latency complex Gammatone topology tuned for sub-millisecond attacks with crest-factor expansion.
  7. **Harmonic** — Composite-basin winner-take-all harmonic competition (`T = 6`) with temporal mask smoothing and true non-winning spectral excess **Bleed** / **Bleed release**.
  8. **Resonate** — Look-ahead STFT-guided 48-mode complex resonator bank with cent-based birth/death partial tracking, whitened excitation, stereo spread and natural frequency-dependent RT60 (`Ring`).
  9. **Clear** — Full-band Nyquist phase-vocoder IPL + Envelope Glide + deterministic shaped noise substitution + temporally smoothed ERB loudness compensation.
  10. **Lattice** — Frequency-warped LPC with guaranteed-stable **Line Spectral Frequency (LSF)** geodesic formant glides, bidirectional LSF formant Q contrast (`Gamma`), and True-Envelope whitened carrier excitation.
  11. **Fracture** — Flux- and beat-grid-triggered spectral-atom interleaving with IPL-coherent blur-freeze and deterministic evolving atom routing for cybernetic glitches.
  12. **Voice** — WORLD/STRAIGHT-class F0 + Envelope Glide + aperiodicity morph for voice-to-voice, voice-to-instrument, and creature design (`Pitch` / `Breath`).
  13. **Convolve** — Zero-padded 2N linear cross-convolution (zero circular wrap-around aliasing) for hybrid impacts, glassy metal, and cinematic textures (`Smear` / `Tilt`).
  14. **Mosaic** — Live concatenative grain-matcher searching a rolling 2.5 s AUX history buffer by RMS, centroid, brightness, and onset flux (`Grain` / `Inertia`).
  15. **Transplant** — Decoupled spectral magnitude and phase morph to apply one source's rhythm/phase onto another's spectral colour (`Smooth` / `Gamma`).
- **FR-011**: Spectral, Weave, Braid, Pulse, Shape Smooth, Shape Crisp, Clear, Lattice, Fracture, Voice, Convolve, and Transplant MUST offer **Resolution** **Fast** / **Balanced** (default) / **Fine** (FFT window size for STFT modes; `16/32/48` bands at 0 latency for Shape modes).
- **FR-012**: Every algorithm MUST expose two contextual fine-tuning knobs next to the pad that relabel when the algorithm changes (mapped onto the stable 39-parameter set):

  | Algorithm | Control 1 | Control 2 |
  |---|---|---|
  | Spectral, Weave, Braid, Pulse, Clear, Lattice, Fracture | **Detail** | **Gamma** |
  | Shape Smooth, Shape Crisp | **Gamma** | **Crest** |
  | Harmonic | **Bleed** | **Bleed release** |
  | Resonate | **Ring** | **Gamma** |
  | Voice | **Pitch** (`Detail`) | **Breath** (`Gamma`) |
  | Convolve | **Smear** (`Detail`) | **Tilt** (`Gamma`) |
  | Mosaic | **Grain** (`Detail`) | **Inertia** (`Gamma`) |
  | Transplant | **Smooth** (`Detail`) | **Gamma** |

  Resolution (FR-011) is a third, separate selector shown only where it applies.
- **FR-013**: Switching algorithm or resolution during playback MUST cross-fade without
  a click, an interruption of sustained audio, a repeated attack or a stuck previous choice.
  This includes changes with the same latency and changes to or from zero latency.

**Transient keep**

- **FR-014**: Fusion MUST offer **Transient keep** (on / off, default off): attacks are
  separated from Input A and Input B, bypass the morph, and are added back to the morphed
  sound, with their A / B balance following the pad.
- **FR-015**: Transient keep MUST provide **Mode** **Punch** / **Fine**, **Length** (how long
  an event is kept), **Sensitivity** (how readily events are detected, with lower
  sensitivity in the bass band) and **Amount** 0–200 % (100 % = original level).
- **FR-016**: Kept attacks MUST stay time-aligned with the morphed sound in every algorithm and
  resolution.

**Formant shift**

- **FR-017**: Fusion MUST offer **Formant shift** (on / off, −24 … +24 semitones, default 0)
  on the morphed sound that changes perceived size without changing pitch.
- **FR-018**: **Shift transients** (default off) MUST decide whether kept attacks are formant
  shifted too.

**File source**

- **FR-019**: The File source MUST load one audio file (drop on the card, browser, or a file
  dialog) in any format Nota's audio import reads, up to 10 minutes, converting it to the
  project's sample rate; loading and analysis MUST happen off the audio thread and MUST NOT
  interrupt playback.
- **FR-020**: The File source MUST offer modes **Loop**, **Level**, **Peak**, **Brightness**
  and **Zones** (default Level); Loop plays a selectable range of the file; Level, Peak and
  Brightness choose, slice by slice, the file slice that best matches the corresponding
  feature of Input A.
- **FR-021**: **Zones** MUST provide an **Input feature** (Level, Peak or Brightness) measured
  on Input A, a **File sort** (Level, Peak, Brightness or Time) that orders the file's
  slices, and three zones (1, 2, 3), each with on, mute, an input range (position and width
  on the Input-feature axis) and a slice range (first and last sorted slice). Overlapping
  zones MUST resolve predictably (the lower-numbered zone wins) and the rule MUST be shown in
  the editor.
- **FR-022**: The File source MUST provide **Slice size** (Min, Short, Medium, Long, Max, 1/16),
  **Min slice** / **Max slice** (the usable part of the file), **Inertia**, **Slice fade**,
  **Skip silence**, **Trigger threshold**, **Spectral range** (Wide, Speech, Full = 0–20 kHz)
  and,
  for 1/16, **File tempo** (from metadata, typed, or derived from an assumed 1, 2, 4 or 8 bar
  loop) with slices triggered on the host's 16th-note grid and following tempo changes.
- **FR-023**: The card MUST show the loaded file's waveform with slice marks, the currently
  playing slice, and (in Zones) the zones.
- **FR-024**: The File source's output MUST be usable both as Input B and as its own mixer
  channel, independently.
- **FR-025**: The loaded file MUST be saved with the project the same way other device-loaded
  audio is (reference plus inclusion in project collect / archive), MUST travel with
  duplicate, copy / paste and presets, and a missing file MUST be reported with an option to
  locate it.

**Mixer and output**

- **FR-026**: Fusion MUST provide a four-channel mixer — **Morph**, **Input A**, **Input B**,
  **File source** — each with level (−∞ … +12 dB), mute, solo, **Low cut** and **High cut**.
  Defaults: Morph 0 dB, the others −∞ dB, cuts open.
- **FR-027**: All mixer channels MUST be time-aligned with each other at the output.
- **FR-028**: After the mixer Fusion MUST provide **Reverb** (Mix, Size, Damping; default Mix
  0), **Output** gain, **Dry/wet** (default 100 %) and a soft-knee **Limiter** (on / off,
  default on) with a "limiting" indicator.

**Behaviour, persistence and integration**

- **FR-029**: Every sound parameter MUST be automatable, persisted with the project, cloned on
  duplicate and restored on undo, through Nota's standard effect parameter path; parameter
  order MUST be append-only.
- **FR-030**: Rendering MUST be deterministic: identical output for the same input at any host
  block size, and the same live, frozen and exported.
- **FR-031**: Processing MUST stay finite (no NaN / infinity, no DC build-up) for any parameter
  combination and any input.
- **FR-032**: Fusion MUST support auto-sleep on silent inputs and wake without a click.
- **FR-033**: The device card MUST follow the Nota design language: an L size (700 × 260) with
  tabs **Morph**, **Transients & formant**, **File source** and **Mixer**, the Morph pad as the
  main graph, an output strip on every tab, and an S size (260) with the pad plus Morph,
  Direction, algorithm and Dry/wet; the card size and active tab are editor state, not
  presets.
- **FR-034**: Nota Fusion MUST appear in the device browser, the command palette (with role,
  aliases such as morph / hybrid / cross-synthesis, and description) and drag and drop, under
  an appropriate category.
- **FR-035**: Nota Fusion MUST ship at least 12 factory presets covering every algorithm,
  Transient keep, Formant shift and the File source (with bundled factory sample files).
- **FR-036**: Fusion MUST have hardware-controller pages, the first one holding Morph,
  Direction and the main algorithm controls.
- **FR-037**: Fusion's parameters MUST be readable and settable through the existing generic
  MCP device tools.
- **FR-038**: The user docs page (EN + RU), `FEATURES.md` and `CHANGELOG.md` MUST describe
  Fusion.

**Latency**

- **FR-039**: Fusion MUST report its current processing latency to Nota's latency
  compensation, so its output stays aligned with other tracks; **Shape Smooth** and **Shape Crisp** MUST report zero.
- **FR-040**: A change of reported latency (algorithm, resolution, transient keep) MUST be
  handled as other latency-changing Nota devices are, and the card MUST show the current
  latency in milliseconds.
- **FR-041**: Input B (sidechain or File source) MUST be time-aligned with Input A inside
  Fusion, so that a sidechain track playing the same material as A yields a hybrid with no
  audible smearing from misalignment.

**Sound quality during playback**

- **FR-042** — Small movements near either edge and across the midpoint MUST preserve
  continuity of level, timbre and stereo placement. The limiter may not conceal a level jump.
- **FR-043** — At neutral settings on dissimilar material, Convolve MUST distinguish the
  direction of articulation. Braid MUST preserve the intended upper sideband in its
  single-sideband component while retaining its separate ring-modulated character.
- **FR-044** — Mosaic MUST search across the recorded 2.5 s in each direction and retire
  overwritten audio. Its Formant control and Resonate's MUST respect FR-017 and FR-018.
- **FR-045** — Both Fracture directions MUST receive the same transport grid events.
  Transplant MUST preserve coherent tonal phases while changing spectral colour.

### Key Entities

- **Fusion device**: a built-in audio effect instance with its parameter set (inputs, morph,
  algorithm, transient keep, formant, file source, mixer, output, editor state).
- **Source B selection**: None, Sidechain (source track / return, Pre / Post tap, gain) or File
  source.
- **Morph position**: Morph and Direction, the pad's two coordinates.
- **Algorithm**: one of fifteen, with its two fine-tuning controls, whether Resolution applies,
  and its latency per resolution.
- **Loaded file**: an audio file reference, its decoded audio at project rate, its tempo, its
  slices and their measured features (level, peak, brightness, time position).
- **Zone**: one of three mappings from a range of an Input-A feature to a range of sorted file
  slices.
- **Mixer channel**: Morph, Input A, Input B or File source, each with level, mute, solo, low
  and high cut.
- **Factory preset**: a named full parameter set, optionally with a bundled sample file.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a listening test with at least 5 participants, at Morph 50 % Fusion's output
  is judged "one new sound" rather than "two sounds playing together" in at least 80 % of
  trials for every algorithm, while a plain 50 / 50 mix of the same inputs is judged "two
  sounds" in at least 80 % of trials.
- **SC-002**: A first-time user can drop Fusion on a track, pick a sidechain source and hear a
  morph in under 30 seconds, guided only by the card.
- **SC-003**: Sweeping Morph or Direction over its full range in 100 ms produces no click: no
  output sample-to-sample jump larger than the one produced by the inputs themselves.
- **SC-004**: Live playback, freeze and export of the same project differ by no more than the
  tolerance the smoke test applies to other effects; renders at host block sizes of 32 and
  1024 samples are identical.
- **SC-005**: On an Apple M1-class machine at 48 kHz and a 256-sample buffer, a project with 8
  Fusion instances (Spectral, Balanced resolution, Transient keep on) plays without dropouts.
  Use active AUX for the current revision. The original file-source run is historical.
- **SC-006**: A 3-minute stereo file is loaded and analysed, ready to play, in under 3 seconds
  on the same machine, with no dropout during loading.
- **SC-007**: With Shape Smooth or Shape Crisp selected, Fusion adds 0 samples of latency; for the other algorithms
  the reported latency matches the measured delay of an impulse through Fusion exactly.
- **SC-008**: Over a 1-hour soak with randomised parameter automation, both inputs fed with
  noise, sine sweeps and silence, the output contains no NaN / infinity, never exceeds the
  limiter ceiling with the limiter on, and has no DC offset above −60 dBFS.
- **SC-009**: Every factory preset produces an audible, finite output with the bundled demo
  inputs, and every parameter survives a save / reload and a duplicate unchanged.

The following quality targets apply to the [specified probes](quickstart.md#dsp-quality-checks).
New numerical tolerances are proposed acceptance limits. Record before and after results
on the same inputs, with any change to a limit documented separately.

- **SC-010 (Endpoint continuity)** — All 15 modes, both directions, 0–6% and 94–100%.
  Adjacent steps of 1 percentage point change integrated loudness by at most 3 LU.
  Stay within 3 LU of the labelled corner throughout each range on matched inputs.
  Check short-time level, log-spectrum and exact corners separately.
- **SC-011 (Formant motion)** — With F2 moving from 900 to 2200 Hz, Weave and Lattice
  retain the guide's dominant F2 at 50% and move it into the intermediate band at 75%.
  Voice reaches that band at 50%. Require a moving dominant peak in both directions.
- **SC-012 (Pitch)** — At Morph 50%, Spectral at defaults and Voice at Pitch 100%
  turn 220 and 440 Hz into 311.127 Hz ±1 Hz in both directions. Each original is below
  −20 dB relative to that component. Separately verify Voice's saved 65% behaviour.
- **SC-013 (Modal tracking)** — Stepped harmonic inputs in Resonate leave stable modes
  in tune without a sweeping tone between unrelated pitches as modes enter or decay.
- **SC-014 (Live switching)** — During the held-tone switch test no 5 ms RMS window
  falls more than 3 dB below the quieter steady reference. The same-latency dry corner
  stays within 0.0001 peak error throughout. Verify final timing against SC-007.
- **SC-015 (Braid)** — On the isolated single-sideband probe, phase separation stays
  within 90° ±3° at the specified frequencies. The unwanted difference tone is at least
  30 dB below the intended sum tone.
- **SC-016 (Clear)** — For one-millionth changes of Morph on either side of 50%,
  RMS of the change stays at least 24 dB below the centre signal in each active channel.
- **SC-017 (Mosaic)** — Retrieve a unique match recorded two seconds earlier with
  Inertia at zero. Once older than 2.5 s it cannot be selected again. Repeat after wrap.
- **SC-018 (Convolve)** — At Morph and Tilt 50%, the two loudness-matched directions
  differ by at least 3 dB in attack-to-body contrast on the impact/pad probe. Swapping
  the inputs reverses the result. Identical inputs are exempt from the contrast target.
- **SC-019 (Formants)** — With held harmonic material, ±12 st shifts in Mosaic and
  Resonate move the dominant envelope peak in the intended direction while keeping
  fundamental pitch within 10 cents of unshifted output. Zero shift matches off.
- **SC-020 (Fracture)** — Each direction receives exactly one grid event per crossed
  sixteenth on the steady-input transport test and none while stopped.
- **SC-021 (Transplant)** — On the sustained harmonic probe, phase locking covers
  detected tonal peaks in both directions and keeps relative phase within the tolerance
  in the validation guide. Preserve the selected source's spectral colour.

## Assumptions

- Fusion is an audio effect, not an instrument; a sound source for B is provided by another
  track or the File source, never generated from MIDI.
- The existing sidechain mechanism (source picker, Pre / Post tap, latency rules, loop
  prevention) is reused unchanged; Fusion takes one sidechain input.
- Stereo is processed per channel with shared analysis where needed to keep the image stable;
  surround is out of scope.
- Internal processing precision is the engine's standard; a separate double-precision switch
  is out of scope.
- "Slice size" names map to fixed durations chosen in the plan phase (roughly 20 ms for Min up
  to about 1 s for Max).
- The reverb and limiter are Fusion's own simple blocks (they may reuse Nota's existing DSP
  building blocks); they are not a substitute for Nota Reverb or Nota Ceiling.
- Factory sample files for File-source presets are original, AGPL-compatible recordings
  shipped with Nota's factory content.
- No new third-party dependency is expected (Nota already has FFT, windowing, filter and
  convolution building blocks); if one becomes necessary its licence is checked per
  `CONTRIBUTING.md`.
- The listening test of SC-001 is run informally by the maintainers with recorded results in
  the PR.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) — file loading and analysis off-thread, the analysed file handed over as an immutable snapshot
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths (one folder per algorithm / block: Params, morph core, transient keep, formant, file source, mixer, output), `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [x] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` (kind, name, param count / round-trip, clone, every algorithm renders audible + finite, latency report, block-size determinism)
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [x] UI change → follows `DESIGN.md` (Studio design language)
