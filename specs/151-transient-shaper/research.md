# Research: Nota Transient

Decisions for [spec.md](spec.md). Each settles one open point from the spec's Assumptions.

## R1 · Kind and slug

- **Decision**: audio effect kind **31**, slug `transient`, display name "Nota Transient".
- **Rationale**: `AudioEffectKind` ends at `Shifter = 30` (`DeviceIds.h`); 31 is the next free value.
- **Alternatives**: none; kinds are append-only.

## R2 · Detection: two envelope pairs in dB

- **Decision**: one stereo-linked detector on `max(|L|, |R|)` of the key (the track's own input,
  or the routed sidechain), after the key high-pass. Four one-pole followers on that level:

  | Pair | Fast follower | Slow follower | Difference (dB, ≥ 0) |
  |---|---|---|---|
  | Attack | attack ≈ 0.1 ms, release = Release | attack = **Speed**, release = Release | `Da = fast − slow` |
  | Sustain | attack ≈ 0.1 ms, release ≈ max(2 × Speed, 10 ms) | attack ≈ 0.1 ms, release = **Release** | `Ds = slow − fast` |

  Gain in dB = `Attack/100 · Da + Sustain/100 · Ds`, clamped to ±24 dB and smoothed by a ~0.5 ms
  one-pole before it is turned into a linear gain.
- **Rationale**: each difference is a ratio of two levels of the same signal, so scaling the input
  scales both followers equally and the difference stays the same: level independence (FR-002,
  SC-002) needs no threshold. The attack pair only differs while an onset rises faster than Speed;
  the sustain pair only differs while a tail decays slower than its fast release. At ±100 % the
  shaper doubles or flattens the measured contrast in dB, which on a strong hit lands in the spec's
  ±18–24 dB range. The exact follower constants are tuned against SC-001 in the tests.
- **Silence**: the followers floor at −100 dBFS, and a soft gate fades the gain to 0 dB as the slow
  level falls from −60 to −70 dBFS, so the noise between hits is not pumped up (edge case).
- **Key gate** (added in implementation, for SC-007): a level-independent detector reads the same
  envelope however far the key high-pass turns it down, so a 50 Hz burst would still trigger
  through a 200 Hz high-pass. The gate therefore also fades the shaping out as the filtered key
  falls from −20 to −32 dB under the raw key, both held by followers with the Release fall, so an
  onset is judged against what came before it. With the high-pass off the two are the same and the
  gate stays open; a kick's click a tenth of the kick's level still triggers fully.
- **Alternatives**: a single follower against a fixed threshold (level-dependent: rejected by the
  issue); RMS followers (slower to catch onsets; peak followers are the usual choice for this
  effect); look-ahead (adds latency: FR-007).

## R3 · Focus split without latency or colour

- **Decision** (revised in implementation): a 4th-order Linkwitz-Riley pair at **Split**
  (`dsp::Lr4Splitter`, per channel) gives `low` and `high`, which sum to a flat-magnitude allpass.
  Focus Low gives `wet = g · low + high`, Focus High gives `wet = low + g · high`, and the dry path
  for Dry/wet is `low + high`, so the two sides of the mix are in phase. Focus Full gives
  `wet = g · x`, dry `x`, and runs no filters. A Focus change cross-fades the two modes over ~20 ms.
- **Rationale**: LR4's outputs are in phase at every frequency, so a gain on one band moves the
  magnitude smoothly from 1 to `g` across Split, with no dip or bump there. At neutral settings
  every Focus mode keeps every frequency's level exactly (SC-003 is a magnitude criterion; the
  split adds only an allpass phase shift), and minimum-phase filters add no latency (FR-007). Each
  band is 24 dB/oct down past Split on both sides: above 1 kHz the low band is more than 60 dB down
  from a 150 Hz split (SC-006), and below 100 Hz the high band is more than 60 dB down from a
  1 kHz split.
- **Alternatives**: the first plan, `out = x + (g − 1) · low` and `x + (g − 1) · (x − low)`: exact
  sample-for-sample at `g = 1`, but `x − low` falls only 6 dB/oct below Split (at 70 Hz under a
  1 kHz split it is −14 dB, so Focus High at +12 dB still lifted the lows by more than 1 dB), and
  `low` is −0.5 in antiphase at Split, which notches Split while the gain is near +9.5 dB;
  a linear-phase FFT split (latency).

## R4 · Key path

- **Decision**: the key is the device's sidechain input when a source is routed
  (`acceptsSidechain() = true`, the base `Device` sidechain interface the Compressor and Shutter
  use), otherwise the device's own input. **Key HP** (20 Hz = off … 2 kHz) runs per channel as one
  (12 dB/oct) or two (24 dB/oct, Butterworth-squared) `SvfFilter` high-pass stages. **Listen**
  replaces the output with the filtered key. The card's Source menu is the existing
  `SidechainSourcePicker`, so a track, or one pad / chain / voice of it, can be the key.
- **Rationale**: no new routing model (spec assumption); the picker, the pre/post tap, the MCP
  `set_device_sidechain` tool and the deleted-source fallback already exist.
- **Alternatives**: an `External Key` on/off parameter like the Compressor's: not in the agreed
  mockup; choosing "This track" in the menu does the same.

## R5 · Clip

- **Decision**: after Gain, `y = x` up to |x| = 0.7, then
  `y = sign(x) · (0.7 + 0.3 · tanh((|x| − 0.7) / 0.3))`; never above 1.0, slope 1 at the knee.
  Dry/wet blends the dry input with this, so the mix stays within full scale when both are.
- **Rationale**: SC-004 needs a hard guarantee and a soft sound; the curve is continuous in value
  and slope. No oversampling, to keep zero latency; the knee keeps aliasing low.
- **Alternatives**: a hard clip (harsh); 2× oversampled tanh (latency and CPU for a safety stage).

## R6 · Parameters in their own units

- **Decision**: the parameters are in musical units (Attack −100…100 %, Speed 1…50 ms, Split
  60…8000 Hz …), like the Compressor, not normalized 0…1.
- **Rationale**: the closest sibling (the Compressor: dynamics with a sidechain key) works this way;
  the MCP interface sets raw parameters "in the parameter's own min..max", so units make
  `set_device_params` and the presets readable; the card maps lin / log itself (the Compressor
  body's `Lin` / `Log` maps). The `nota-instrument` skill prefers normalized values, but only as a
  default; the order stays append-only either way.
- **Alternatives**: normalized 0…1 (AutoFilter, Shifter): MCP users would have to know each curve.

## R7 · Telemetry for the card and MCP

- **Decision**: `scopeRead` publishes scalars then rings, like the Compressor:
  scalars — live attack gain, live sustain gain, total gain, input / output / key peak, sample rate,
  external key, point length; rings of `kEnvN = 2048` points at 1 ms (2 s) — input max, input
  min, attack gain dB, sustain gain dB; then `kKeyN = 2048` samples of the unfiltered key for the
  spectrum. Most boost / most cut over the last second are computed by the reader from the gain
  rings.
- **Rationale**: the Shape graph needs the waveform (min / max per point) and the gain split into
  its attack and sustain parts — that split also tells a drag on the graph whether it is over an
  onset (Attack) or a tail (Sustain). The audio thread writes into pre-sized arrays and publishes
  the write index atomically (AR-6).
- **Alternatives**: a level-only ring (cannot draw the waveform or route the drag).

## R8 · Card

- **Decision**: `TransientDeviceBody` on `CardLayout` (`Large` with tabs Shape / Key, `Mini`,
  `KnobColumn`, `Output`, `Head`, `Rows`, `ReadoutBox`), `FullBleed`, the S / L size from the
  appended `View` parameter (`CardLayout.SizeToggle`). New views in `Controls/TransientViews.cs`:
  `TransientShapeView` (waveform, gain line, ±12 dB scale, vertical drag routed to Attack or
  Sustain) and `TransientKeyView` (key spectrum, high-pass curve, one draggable point). The Key view
  is new rather than the Compressor's `CompKeyView`, which carries LP and Q handles this device does
  not have.
- **Rationale**: the agreed mockup and DESIGN.md § Card layout; `CompressorDeviceBody` is the closest
  working example of every piece (tabs, sidechain picker, telemetry, output strip).

## R9 · Presets and MCP

- **Decision**: 16 factory presets in `FactoryPresetCatalog` (`Section("Transient")`, `Fx("transient",
  31, …)`): Punchy kick, Tight snare, Less room, Soft pick, plus Snappy toms, Fat snare, Click
  kick, Smack bus, Short hats, Tame cymbals, Pluck guitar, Soft keys, Dry vocal, Room up, Low punch
  (Focus Low), Air snap (Focus High). MCP: a profile `nota-transient.json` (raw parameters,
  readouts), a `[ProfileRead]` method in `DeviceTools` that turns the telemetry into readouts, and a
  device skill `Devices/Skills/nota-transient/SKILL.md`.
- **Rationale**: MCP moved from per-device read/set tools to one interface with profiles
  (`DeviceInterfaceTools`, specs/143 part A); the Compressor and Shutter show the shape.

## R10 · Rise and Lookahead (amendment from the manual test)

**Decision**:
- **Rise** (0–20 ms, default 0): the attack gain moves away from 0 dB through a one-pole with
  a time constant of Rise / 3, so it is about 95 % in after Rise. Moving back toward 0 dB keeps
  the existing 0.25 ms smoothing. Rise 0 uses that same 0.25 ms smoothing both ways, so the
  output is the one from before Rise existed. Sustain is untouched.
- **Lookahead** (off by default): the sound goes through a fixed 20 ms delay and the device
  reports 20 ms (rounded to samples) as its latency, so the engine's delay compensation keeps
  the track in time (it recomputes compensation when a parameter changes a device's latency).
  Both gain parts are delayed by the same 20 ms, so sustain keeps its timing. With Lookahead
  on, Rise no longer slows the detector's attack gain; instead a pre-ramp
  (`TransientLookahead.h`) reads the attack gain Rise further ahead in its delay line and, when
  a larger boost or cut is coming, ramps straight to it so it is in on the hit's first sample
  (a larger one further ahead re-aims the ramp). After the hit the contour is the Rise 0 one,
  so the hit gets its full boost or cut and Rise sets how gently the gain gets there before it.
  Listen plays the filtered key through the same 20 ms delay.
  (First draft, dropped in implementation: delaying the attack gain by 20 ms − Rise. The boost
  already decays while it ramps, so that put its peak before the hit.)
- The delay lines are sized in `setSampleRate` (20 ms + 2 samples), written every sample and
  cleared on `wake`.
- The card's rings record the delayed input and the gains as applied, so the Shape graph
  shows what is heard.

**Rationale**: a rise time on the attack gain is what transient shapers usually offer for the
speed of the attack. It keeps the shaping level-independent and needs no timing compensation,
because the hit itself is not moved. A fixed lookahead is the standard way to let a ramp finish
before the hit: the latency depends only on the switch, so turning Rise never makes the engine
realign the tracks. 20 ms covers the whole Rise range.

**Alternatives considered**:
- A noise gate with a threshold that opens on the attack detector, with the playback moved by
  the ramp time (the first proposal): a threshold brings back the level dependence FR-002
  rules out, and moving the sound with the knob means a latency that changes as the knob
  turns, so every move realigns the tracks (a dropout) and the knob cannot be automated
  cleanly.
- Lookahead equal to Rise: the same moving-latency problem.
- A short fixed lookahead (5 ms) with Rise up to 50 ms: the ramp could only start 5 ms early,
  so for most Rise values it would still not be in when the hit lands.
