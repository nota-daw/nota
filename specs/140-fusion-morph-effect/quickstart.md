# Quickstart & Validation Guide: Nota Fusion

**Feature**: `140-fusion-morph-effect` | **Issue**: `nota-daw/nota#1340`

## Prerequisites

- macOS (Xcode CLI tools, CMake >= 3.24, Ninja, `clang-format`) or Linux/Windows per [`BUILD.md`](../../BUILD.md).
- .NET 10 SDK (`dotnet --version`).

## 1. Build Native Engine & Format Check

```bash
clang-format -i src/native/nota.engine/modules/devices/src/effects/fusion/*.h \
                src/native/nota.engine/modules/devices/src/effects/fusion/*.cpp
cmake --build src/native/nota.engine/build --target nota_devices nota_engine test_headers_compile
```

## 2. Build Managed App & Run Fast Fusion Smoke Tests

```bash
dotnet build src/managed/Nota.App -c Release
dotnet run --project tests/Nota.SmokeTest -- --fusion
```

The Fusion checks in `FusionTests.cs` exercise the following behaviour.

- Device kind 29, 79 parameter slots, parameter round-trip, track duplication and the pre-FX tap.
- Pad corners in Spectral and Shape Smooth, movement of the partials in both directions, articulation in Weave and sum frequencies in Braid.
- Full 100 ms Morph and Direction sweeps with 220 Hz and 440 Hz probes. Check the maximum inter-sample step against the larger dry input step for each algorithm.
- All nine algorithms with measured impulse latency, bit-identical output for 32 and 1024 frames, and agreement between live and offline buffers. A separate Shape test checks freeze.
- A file captured in a preset and a saved project, rack and Rhythm file edits, zone priority, tempo metadata, long slice tables, and frequency ranges for brightness.
- Mixer, reverb, limiter and all 14 factory presets.

Also audition transients with Punch and Fine, formant shifting, and changes of algorithm during playback. Check undo and redo with the card open.

## 3. Run Full Verification & Desktop Architecture Gates

```bash
./scripts/build.sh
dotnet run --project tests/Nota.SmokeTest -- --engine-boundary
dotnet build Nota.sln -c Release
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check
```

All commands must exit `0` with zero new architecture findings, zero missing localization keys, and 100 % passing smoke tests.

## 4. Compare hybrid sounds

Set Morph to 50%, Direction to 0%, Dry/wet to 100%, and use only the Morph mixer channel.
First check the synthetic probes in `--fusion`. A 220/440 Hz pair should produce 330 Hz in
Spectral, with 275 and 385 Hz at 25% and 75% respectively. The 180/300 Hz harmonic series should produce a 240 Hz series. Braid should
add a 660 Hz component for the first pair.

For SC-001 render a voice and a sustained instrument, then percussion and a ringing
texture. Match loudness between each hybrid and the 50/50 input mix. Randomise the order
and ask each of at least five listeners to mark each clip as one sound or two.
Record the per-algorithm and control percentages separately. Frequency probes alone
cannot establish the listening result.

## 5. Verification record, 18 December 2026

- The macOS arm64 run of `scripts/build.sh` with `NOTA_UNIVERSAL_BINARY=OFF` passed 61 native tests, 233 xUnit tests, the headless checks, smoke tests and plugin scan checks. The Fusion section passed 88 checks. The architecture check reported zero keys above candidate limits.
- With 220 and 440 Hz probes at the midpoint, the 330 Hz amplitude was 0.148 and the stronger original component was 0.00012 in the A to B direction. Reversing direction gave 0.149 and 0.000052. All nine algorithms passed both 100 ms sweeps on this pair.
- A separate 48 kHz stereo test processed 400 seconds per algorithm with noise, sine sweeps and silence. The test randomized the pad, shaping, transient, formant, reverb and output parameters every 4096 samples. Across 172,800,000 frames the peak was 0.988553, all samples were finite and the largest absolute channel mean for a mode was 0.000213.
- On an Apple M2, eight Spectral instances with Balanced resolution, Transient keep and File source ran through the engine device callback at 48 kHz in 256-frame blocks. A three-minute stereo WAV loaded during playback in 0.317–0.324 seconds. Across three short runs after the build, the longest measured block after warm-up was 4.908 ms against a budget of 5.333 ms. One run concurrent with other build and test work reached 19.088 ms. Verify sustained playback with an audio interface before signing off SC-005 and SC-006.
- A separate save and reopen check retained all 79 slot values. The last slot held its default editor view.
- The strict build compiled Fusion and the WAV codec. The full warnings-as-errors build remains blocked by diagnostics in unrelated custom device and engine code, including `CustomDeviceCore.cpp`, `MidiFanIn.h` and `MidiNoteBook.h`. No compiler or test threshold was relaxed.
- SC-001 and SC-002 still require human participants. No commercial reference recording was used in these measurements.
