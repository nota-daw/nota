<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug test for live recording waveform jumping and vertical seams

- Slug: `live-rec-waveform-1327`
- Source: issue #1327
- PR: #1354

## Tests

1. **Native self-test (`RecordingOps::audioRecordSelfTest`, run by `c_abi` in `ctest`):**
   - Feeds 24,000 frames (1 beat at 120 BPM, 48 kHz) with a 1-sample spike at frame 1031 (`+0.9`) and frame 23999 (`-0.85`).
   - Asserts `audioRecordPeaksRange` and `audioRecordPeaks` capture both spikes without decimation or dropped remainder.
   - Asserts buckets past the captured end return sentinel `min > max`.
   - Grows the take 3x (to 72,000 frames, past the 65,536-frame L2 block size) and asserts `[0, 1)` peaks remain bit-identical and a coarse 1-bucket `audioRecordPeaks` read still preserves both spikes via L2.
   - Runs a loop take (24,000 frames), overwrites frames `[0, 1024)` with `0.8` then wraps and overwrites with `0.1`, verifying peak blocks recompute both upward and downward without affecting untouched buckets.
2. **Managed smoke test (`tests/Nota.SmokeTest/Program.cs`, `-- record from another track --`):**
   - Calls `Recorder.ReadAudioRecordPeaksRange` mid-take and checks: non-zero signal over `[0.0, 0.5)`, sentinel `min > max` buckets over `[10.0, 11.0)`, and bit-identical `[0.0, 0.5)` peaks after capturing 10 more blocks.
3. **Architecture check (`tests/Nota.ArchitectureTests`):**
   - `--check --base origin/develop` with `SIZE|Nota.App:Nota.App.ArrangementView.LaneControl|` lowered from `2268` to `2264`.
4. **Manual verification:**
   - Verified in Release `Nota.App.exe` recording audio in Arrangement view: waveform stays fixed with no jumping or vertical seams.

## Results

| Check | Result |
| --- | --- |
| Native `ctest` (full suite) | PASS: 73/73 (commit `6bc71b80`) |
| Native `ctest -R c_abi` | PASS: 6/6 (commit `016f3cfe`, exercises `audioRecordSelfTest` including L2) |
| `Nota.SmokeTest` range peak checks | PASS: 3/3 (`read signal`, `sentinel buckets`, `stay identical as the take grows`) |
| `Nota.SmokeTest` full suite | 1 unrelated failure: `RenderPoolTests` `overloaded: at most 5 late blocks within 50 ms` (timing sensitive on Windows) |
| `Nota.ArchitectureTests --check --base origin/develop` | PASS: `1581 keys, 0 above candidate limits` |
| `Nota.App` Release build | PASS: 0 errors |
