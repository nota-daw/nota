<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Fix: Arrangement automation render timing

- **Slug** `issue-1206` from the assessment in this session
- **Fixed** 2026-12-05
- **Assessment** [assessment.md](assessment.md)
- **Status** Applied (macOS verified; Windows/Linux unverified)

## Summary

The first stage of #1206 gives Aurora Pitch Bend a sample-positioned arrangement curve. Both voice renderers evaluate it on the Transport clock, including when a MIDI event divides a track render. The instrument keeps its scalar parameter path for manual overrides, CV destinations and idle transport.

## Changes

| File | Change |
|---|---|
| `AutomationRender.h` | Read-only render context and curve cursor with right-continuous steps |
| `Instrument.h`, `RenderHelpers.h`, `RenderMidiAndSynth.cpp` | Pass the context to an instrument for the lifetime of its current render and preserve its MIDI-relative offset |
| `WavetableSynth.*`, `WavetableInternals.h` | Apply the bend to the oscillator, with one multiplier per sample shared across voices |
| `ArrangementAutomationRenderTests.cs`, `Program.cs` | Regression coverage through the C ABI, including actual Freeze capture and playback |
| `CHANGELOG.md` | Record the scoped fix |

## Tests Added or Updated

- `--automation-render` covers linear sweeps at three sample rates, curved segments, an exact step, seek and loop, serial and batched voices, MIDI subdivisions and manual override.
- A headless C ABI check verified that CV taking precedence over the same Pitch Bend parameter still holds.

## Local Verification

The native universal Release build and the focused smoke group passed. The strict build stopped at existing signedness errors in MIDI headers. See [test.md](test.md) for the full check results.

## Deviations from Assessment

The tempo-map and MIDI subdivision tests use separate fixtures. Combining a fractional MIDI note onset with a tempo map showed existing note-timing differences even with a static pitch. The loop comparison excludes 96 frames on either side of the wrap because the mix declick length depends on the surrounding callback.

## Follow-ups

- Apply the shared curve clock to the remaining endpoints in #1206. This includes other native parameters, rack controls, MIDI effects and hosted plug-ins.
- Benchmark dense automation again as endpoints migrate. A local serial stress fixture with 24 moving Aurora lanes added roughly 0.21 ms of CPU time per 512-frame block.

## Mixer stage

Track, group, Return and Master gain and pan now evaluate arrangement curves at each rendered sample. Both graph paths use the same mixer reader, including post-fader routing taps, sends and internal capture. Group balance stays at unity when centered. Ordinary tracks and returns use the configured pan law and its existing transition.

Master gain runs after its effect chain and pan, before the final safety clamp. Master effects keep their existing block-based parameter reads. The existing transport anchors provide musical position for Master automation through seeks and wraps.

Freeze still captures post-device and pre-fader audio. The live mixer applies the fader and pan curves when playing that capture.

The shared clock and cursor use immutable lane data and existing render buffers. No project or C ABI changes were required. See the [mixer verification](test.md#mixer-stage-verification) for signal and timing comparisons.

## Native device and rack stage

The render context now looks up a lane by its compiled device or instrument endpoint. The lookup keeps the published track and rack bindings, and resolves a nested endpoint against the live rack when its generation changes. Effect, Instrument and Drum Racks forward the same context and advance its offset across scratch-buffer and MIDI subdivisions.

Utility Gain now uses a per-sample decibel target with its existing gain smoother. This reaches the ordinary and explicit output graphs, Master and Effect Rack children. Aurora uses the same lookup for Pitch Bend on a track or as an Instrument or Drum Rack child.

The render reader keeps the scalar path for parameters also written by CV, Arp routing or a rack macro. This preserves the order of those writes. Bypassed devices, freeze capture and device latency configuration keep their existing paths.

## Hosted plug-in and general native endpoint stages

| File | Change |
|---|---|
| `AutomationRender.h`, `RenderAutomationClock.h`, `Transport.cpp` | Added `sampleAtBeat`, `transportInfoAtSample`, `AutomationPieceTime`, `kAutomationGridFrames = 64.0`, generalized `AutomationRenderContext::visitLanes`, added shared `forEachAutomationPiece` / `applyAutomationSample` helpers, and evaluated `Transport::transportInfo(sample)` BPM from `map_->clockBpm(ppqPosition)` at the piece sample |
| `RenderParameterAutomation.{h,cpp}` | Generalized compiled/live endpoint lookup across `DeviceParam`, `PluginParam` (excluding latency params and stepped instrument lanes), `MidiDeviceParam`, and `MidiFx` override precedence |
| `Device.{h,cpp}`, `Instrument.{h,cpp}`, `MidiDevice.{h,cpp}`, `AutoShift.h`, `Utility.{h,cpp}`, `WavetableSynth.cpp` | Single-layer piecewise splitting (`forEachAutomationPiece` + `applyAutomationSample`) in base `Device` (stereo, planar sidechain, `hasSavedKeys_` fast-path gating for `clearSavedKeys()`, and `Device::processSlice` with `ScopedDeviceKeySlice` keeping sliced MIDI storage alive across virtual `processWithAutomation` + empty-slice `setMidiKeyBlock` clearing for `AutoShift`/`Shutter`), `Instrument` (`renderAt` + `renderWithAutomation` preserving sidechain/key slices even without automation), `MidiDevice`, and forced-inline (`NOTA_ALWAYS_INLINE`) hot path in `Utility` (`processBlock` + `kweight`/`catmull`/`truePeak`/`isp`) for zero instruction-count regression |
| `RackDevice.{h,cpp}`, `RackInstrument.{h,cpp}`, `DrumRack.{h,cpp}`, `MidiRack.{h,cpp}`, `RackRender.h` | Applied Rack macro curve automation per piece and forwarded `AutomationRenderContext`, `renderAt(..., offset)`, `processSlice(..., keyOffset)`, and MIDI piece slices into child chains |
| `RenderBlockLoop.cpp`, `RenderMainAudio.cpp`, `RenderGraphExecutor.cpp`, `RenderMidiAndSynth.cpp`, `RenderSessionAndMonitor.cpp`, `RenderLiveMidi.cpp`, `RenderHelpers.h`, `EngineRuntime.h` | Propagated `AutomationRenderContext` into sidechain taps, MIDI effect chains, synth `blockMidiWithAutomation`, timed `playEvents` instrument piece slicing (`setTransportInfo` + `pluginParamSet` + `eventOffset` rebase), Effect Racks, and Master insert chains; evaluated `Instrument::applyAutomationAt` before note/expression delivery and cleared saved keys via RAII guards |
| `Device.{h,cpp}`, `Instrument.{h,cpp}`, `RackCore.h`, `RackRender.h`, `RackDevice.{h,cpp}`, `RackInstrument.{h,cpp}`, `DrumRack.{h,cpp}` | Preserved block-scoped root sidechain and MIDI key state across Rack sub-chunks (`rebindKeySlice` / `rebindSidechainSlice`) and evaluated Rack macro / pad automation at event sample offsets before `noteOn` (`DrumRack::applyAutomationAt`, `RackInstrument::applyAutomationAt`, and `midiChainAt` delivery) |
| `AutoFilter.{h,cpp}`, `Eq.{h,cpp}`, `EqDsp.cpp`, `Prism.{h,cpp}`, `DynamicEq.{h,cpp}`, `DynamicEqDsp.cpp` | Persisted control-rate sub-block counters (`ctrlLeft_` / `ctrl_` / `ctrlPos_` wrapped mod `kCtrl`), and kept `DynamicEq` dynamic band filter gain fixed per 16-sample control tick (`dynAppliedDb_`) across partial callback boundaries |
| `HostedRenderPoolTests.cs`, `ArrangementAutomationRenderTests.cs`, `Program.cs` | Added `--hosted-automation` (incl. VST3 EffectRack macro + sidechain), macOS `AUDelay` automation parity in `--hosted-au-pool`, and Track/Master/Rack/Instrument/MIDI/`Eq` Natural Phase/`DynamicEq` dynamic band/`DrumRack PadTune` step regression checks in `--automation-render` |
| `CHANGELOG.md` | Expanded `#1206` release entry to cover all migrated endpoints |

### Deviations / Notes
- Apple `AUDelay` and native/VST3 piecewise runners sample continuous curves on the 64-frame song-clock grid and split exactly on `stepBeat` step discontinuities; `Rhythm` and `Twin` preserve their sample-exact `ParamLaneSteps` mechanism for stepped selectors while continuous parameters use piecewise slicing without mid-block `setTransport` resets.
- Strict native build still fails only on pre-existing signedness warnings in untouched `MidiNoteBook.h` / `MidiFanIn.h` headers; `ctest` `nota_devices` still reports the pre-existing `19 instrument kinds registered` baseline check (20 registered with `ExternalMidi`). Windows and Linux runs remain to be verified in CI.
