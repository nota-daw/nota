<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Verification: Aurora Pitch Bend render timing

- **Slug** `issue-1206` from the fix in this session
- **Tested** 2026-12-05
- **Assessment** [assessment.md](assessment.md)
- **Fix** [fix.md](fix.md)
- **Result** Pass (macOS verified; Windows/Linux unverified)

## Summary

The original Aurora fixture matches playback on macOS Apple Silicon in the offline bounce and when playing the frozen track. This verifies the first endpoint in #1206.

## Checks Performed

| Check | Result | Notes |
|---|---|---|
| Regression before the fix | Fail as expected | All seven initial comparisons failed. At 48 kHz, the reference and offline PCM had a relative RMS error of about 1.31. |
| `--automation-render` | Pass | All 11 checks passed on the updated build. The step at sample 4709 changes the oscillator output at 4710, after the first phase advance with the new bend. |
| CV destination, direct C ABI probe | Pass | A CV link with neutral base and zero depth retained priority over the bend curve. Output matched neutral bend sample for sample. |
| `--routing-freeze` and `--lfo-export` | Pass | Existing routing, latency compensation, frozen-track and LFO export regressions passed on the updated build. |
| Full managed smoke suite | 2 timing failures | The run before the final normalization check passed the Aurora regressions. Its unautomated 64-frame overload fixture missed the two render deadline limits. |
| Isolated 64-frame overload recheck | Pass on updated build | Baseline had 15 late blocks after warmup and a burst of 5. Updated had 24 late blocks and a burst of 3, within both limits. Each load was calibrated separately. |
| Native universal Release and managed build | Pass | Local build with the usual Release warning configuration. |
| Native `ctest` | 11 of 12 | The selected header, DSP, engine and C ABI tests pass. `nota_devices` expects 19 registered instrument kinds. The untouched baseline also registers 20. |
| Strict native build | Blocked | Existing signedness diagnostics in files including `MidiNoteBook.h` and `MidiFanIn.h` are errors in this configuration. |
| Formatting and include checks | Pass | Ran `clang-format -i` on all changed native files. The two changed translation units gave no missing or unused include diagnostics in `clangd --check`. The latter emitted errors testing automated extract-function and type-expansion actions. |

## Output Excerpts

The linear sweep exported identically to playback at 44.1, 48 and 96 kHz. Relative RMS error for actual frozen playback stayed below `4.4e-10`. The independent curved sweep matched across 509- and 8192-frame blocks outside the existing loop declick's span.

A local diagnostic measured five runs per case with 24 simultaneously sounding Aurora tracks, 512-frame blocks at 48 kHz and zero worker threads. Baseline medians were 544 µs without automation and 546 µs with curved automation. The first implementation measured 534 µs and 755 µs respectively. This is a local CPU-time check, with the formal cross-platform performance gate still outstanding.

## Residual Risks

- The migrated endpoints cover the mixer and the native devices and rack children listed below. Other native parameters, rack controls, MIDI effects and hosted parameter automation still need migration.
- Combining a non-grid MIDI note start with a mapped tempo and loop can already change PCM between partitions with the pitch lane removed. The regression fixtures check tempo, looping and MIDI subdivisions independently.
- Playback was exercised through the device callback entry point without physical audio hardware. Windows and Linux remain unverified.

## Recommendation

Keep #1206 open while the remaining endpoint classes adopt the render clock and pass the performance and parity checks.

## Mixer stage verification

| Check | Result | Notes |
|---|---|---|
| Regression before mixer changes | Fail as expected | All 12 initial mixer comparisons failed on the Aurora-stage engine. |
| `--automation-render` | Pass | All 24 checks passed. Thirteen cover the mixer and eleven cover Aurora. |
| Mixer parity | Pass | Track, Group, Return, explicit track output and Master match sample for sample with 509- and 8192-frame blocks in Balance and Stereo. |
| Frozen playback | Pass | Matching initial pan-law state produced identical PCM with 509- and 251-frame callbacks on live and frozen tracks. |
| Master step and musical position | Pass | The outgoing gain takes effect at sample 8880, measured at a ratio of 0.2222. The tempo-map seek and wrap comparison matches outside the existing mix declick. |
| Existing managed regressions | Pass | `--tempo`, `--panlaw`, `--return-automation`, `--routing-freeze`, `--main-routing` and `--main-hybrid` passed. |
| Native Release and `ctest` | Pass, with one baseline test failure | Eleven of twelve native suites passed, including standalone headers. `nota_devices` still expects 19 registrations while the baseline has 20. |

The local five-run CPU comparison at 48 kHz used 24 audio tracks, 512-frame blocks and zero render workers. Without automation, medians were 102 µs before and 98 µs after. With both curved fader and pan lanes moving on every track, medians were 97 µs before and 447 µs after. The older engine sampled both controls once per block. The increase for per-sample automation is roughly 0.35 ms of the 10.67 ms callback budget in this fixture.

## Native device and rack verification

| Check | Result | Notes |
|---|---|---|
| Regression before device and rack changes | Fail as expected | All seven initial comparisons failed. Utility Gain showed a relative RMS error of about 0.72. Aurora in Instrument and Drum Racks showed about 1.30. |
| `--automation-render` | Pass | All 35 automation checks passed, including 11 checks for this stage. |
| Utility Gain | Pass | Bit-identical export in the ordinary graph, explicit output graph, Master and Effect Rack. The frozen Effect Rack differed by `1.57e-10` relative RMS. |
| Aurora in racks | Pass | Bit-identical export for Instrument and Drum Rack children. Frozen playback differed by `3.97e-10` relative RMS. |
| Competing control sources | Pass | The Utility Gain fixtures null when CV or a rack macro has the later scalar write. |
| Rack, routing and sidechain regressions | Pass | `--racks`, `--rack-presets`, `--routing-freeze`, `--main-routing`, `--main-hybrid` and `--sidechain-sync` passed. |
| Existing VST3 and AudioUnit render regressions | Pass | `--hosted-render-pool` and `--hosted-au-pool` passed. These checks cover compatibility with the native changes. Hosted parameter timing remains a separate stage. |
| Native Release and `ctest` | Pass, with one baseline test failure | Eleven of twelve suites passed. `nota_devices` still expects 19 registered instrument kinds. |

A five-run check with 24 Utility instances at 48 kHz and 512-frame callbacks measured medians of 322 µs before and 317 µs after without automation. With a curved Gain lane on every track, the medians were 332 µs before and 607 µs after. In this fixture, sampling the Gain curve added about 0.28 ms of CPU time per block.

## Hosted plug-in & general native endpoint verification (final)

| Check | Result | Notes |
|---|---|---|
| `--automation-render` | Pass (59/59 automation assertions) | Covers Mixer (Track/Group/Return/ExplicitOutput/Master + Balance/Stereo + Freeze + step), `Utility` (Track/ExplicitOutput/Master/EffectRack/Freeze + Dual Gain+Balance + CV/Macro overrides), `AutoFilter` (Track/Master/EffectRack — `0,00E+000`), `AutoPan` (`0,00E+000`), `Eq` Band 3 Gain (`Zero Latency` and `Natural Phase` — `0,00E+000`), `DynamicEq` dynamic band (export `0,00E+000`, Freeze `2,63E-010`), `Volt` Filter 1 Freq (export `0,00E+000`, Freeze `7,32E-010`), `Aurora` (Filter+Bend, Racks, 44.1/48/96 kHz, Freeze, tempo/seek/loop/step 4709), `Rhythm` Volume + `bank_switch` (`0,00E+000`), `EffectRack` (incl. sidechained `Compressor` with macro automation — `0,00E+000`, `keyDelta=8,79E-002`), `InstrumentRack` macros, `DrumRack` (incl. `PadTune` step on exact hit sample 4709 — `0,00E+000`), and `MidiVelocity` / `Arpeggiator` / `MidiRack` macro (`0,00E+000`). |
| `--hosted-automation` | Pass (14/14) | Covers VST3 Insert (`0,00E+000`), step at sample 4709 (`ratio 4,000`), PlanarSidechain (`0,00E+000`), Master (`0,00E+000`), EffectRack (export `0,00E+000`, Freeze `5,82E-011`), EffectRack macro + sidechain key (`0,00E+000`, `key=5,69E-003`), InstrumentRack (export `0,00E+000`, Freeze `5,82E-011`), and tempo-map after seek (`0,00E+000`). |
| `--hosted-au-pool` | Pass (5/5) | Includes macOS system `AUDelay` automation playback (`509`) vs export (`8192`) parity (`0,00E+000`). |
| `--hosted-render-pool` | Pass (40/40) | Existing VST3 render pool, hangover, planar/parallel, and graph mutation suites pass. |
| Default + standalone smoke suites | Pass | Full default `Nota.SmokeTest` suite passed (`SMOKE TEST PASSED`, covering `--racks`, `--routing-freeze`, `--main-routing`, `--main-hybrid`, `--lfo-export`, `--tempo`, `--panlaw`, mixer, and arrangement automation), along with standalone `--perf` (`0` of `4125` late). |
| `./scripts/build.sh` | Pass (exit 0) | Built universal `arm64+x86_64` Release engine, ran `nota-scanner-selftest`, compiled managed solution, passed the full `Nota.SmokeTest` suite (`SMOKE TEST PASSED`; 16 tracks `0,0 %` idle workers / `27,9 %` vs `31,1 %`, 159-track overload `16` of `4125` late after warm-up, burst max `4`), `--scan-scale`, `--default-scan-paths`, and `--default-scan-paths-upgrade`. |
| Native `ctest` | 11/12 Pass | `nota_core`, `nota_math`, `nota_meter_map`, `nota_media`, `nota_dsp`, `nota_pluginscanner`, `nota_pluginhost`, `nota_io`, `headers_compile`, `nota_engine_cpp`, and `nota_c_abi` all passed; `nota_devices` failed only the pre-existing `FAIL: 19 instrument kinds registered` baseline check. |
| `clang-format -i` & `clangd --check` | Pass | Formatted all modified/new native C/C++ files with `clang-format -i`; verified zero new errors in build output and zero AST/missing/unused-include diagnostics in `clangd --check` across modified `.cpp` translation units. |

## Platform Scope
All checks above executed on macOS Apple Silicon (`arm64` + universal `arm64+x86_64` build). Windows and Linux remain to be verified on CI runners.
