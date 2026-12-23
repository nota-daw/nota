<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug test for track-input recording losing idle blocks

- Slug — `record-from-track-idle-skip`
- Source — issue #1325

## Test

`tests/Nota.SmokeTest/TrackInputRecordTests.cs` (registered as `--issue-1325` and appended to the main suite after the "record from another track" block).

Scenario: 120 BPM, 4/4, 44.1 kHz; BassSynth track with a MIDI clip (notes at beats 0, 1, 2, 4, 5, lengths 0.5/0.25/0.5/0.25/3); audio track with input set to the instrument and armed; record 8 beats in 480-frame blocks with a poll per block; stop. Checks:

1. The take clip length is 8 beats (the played time), tolerance 0.02 beat.
2. Muted-source playback of the take: the attacks land on beats 0, 1, 2, 4, 5 (tolerance 0.02 beat).

## Results

| Tree | `dotnet run --project tests/Nota.SmokeTest -c Release -- --issue-1325` |
| --- | --- |
| Unfixed | FAIL — take 4.702 beats ≠ 8; attacks after the first gap slide onto each other |
| Fixed | PASS — 2/2 |

Full smoke suite on the fixed tree: 8870 PASS, 1 FAIL — `overloaded: at most 9 late blocks within 50 ms`, the render-pool overload timing check (no recording involved, so `recSource` is false and the leaf path is identical to before; timing sensitive on Windows).
