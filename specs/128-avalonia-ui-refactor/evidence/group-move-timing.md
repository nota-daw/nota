# 009 · Group move timing

[Spec](../slices/009-group-move/spec.md) · [Tasks](../slices/009-group-move/tasks.md) · [Evidence](group-move.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

This file covers T002 (base traces) and T007 (comparison), following the [performance protocol](../quickstart.md#performance-comparison).

## Setup

- **Builds:** base is `cfd32a54` (develop). The candidate is `7e1bcf8f`, which has the policy and both fixes. The later `dd7e6ad4` only changes how a drop names its destination tracks. That code runs once per release, not once per pointer move.
- **Machine:** AMD Ryzen 7 5700G, 8 GB RAM, Windows 10 x64, .NET SDK 10.0.404, Release builds of both. The native engine was built once and copied, so both sides use the same binary.
- **Instrumentation:** a temporary harness, identical in both builds and not committed. It ran the real `ArrangementView` in the headless Avalonia platform with Skia drawing, 1400 × 900, on a 12-track project with three audio rows. Each instrument track had two four-beat MIDI clips, at beats 4 and 12; the first clip held 16 notes.
- **Gesture:** each gesture selects the first clip on tracks 0, 1 and 3, the original owners, and grabs the clip on track 0. It then makes 40 pointer moves across eight rows and ten beat positions, so the shift is refused, accepted and refused again. The release alternates: odd gestures press Esc first through `CancelActiveGesture`, the focus-loss path, and even gestures commit. Every gesture is undone, so each one starts from the same project.
- **Measures:** time from a pointer move through the dispatcher pump and one rendered frame (frame), and the same up to the pump (input). Managed bytes allocated on the UI thread per move. The engine's xrun counter delta.
- **Transport:** the stopped runs keep the audio device off. The playing runs start the device, loop bars 1–8 and play throughout with master volume at zero. Every playing run was still playing at its end.
- **Runs:** 30 s warm-up, then 60 s measured, about 1,000 moves and 25 gestures per run. Base and candidate alternate in three pairs, stopped and playing separately. Raw JSON lines stayed outside Git.

## Results

| Pair | Transport | Build | Frames | p50 ms | p95 ms | p99 ms | Max ms | Input p95 ms | Bytes per frame | Xruns | p95 vs base |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | stopped | base | 1000 | 56.22 | 57.41 | 58.68 | 73.8 | 54.88 | 16,396 | 0 |  |
| 1 | stopped | candidate | 1000 | 56.16 | 57.38 | 58.05 | 71.7 | 54.86 | 16,230 | 0 | -0.1 % |
| 1 | playing | base | 1000 | 56.23 | 57.57 | 59.70 | 70.5 | 54.97 | 16,195 | 0 |  |
| 1 | playing | candidate | 1000 | 56.55 | 57.79 | 58.33 | 59.3 | 55.13 | 16,290 | 0 | +0.4 % |
| 2 | stopped | base | 1000 | 56.03 | 57.32 | 58.12 | 60.2 | 54.78 | 16,321 | 0 |  |
| 2 | stopped | candidate | 960 | 56.31 | 59.34 | 75.75 | 116.5 | 55.92 | 16,376 | 0 | +3.5 % |
| 2 | playing | base | 1000 | 56.18 | 57.58 | 62.35 | 71.4 | 54.94 | 16,399 | 0 |  |
| 2 | playing | candidate | 1000 | 56.17 | 57.61 | 59.93 | 70.2 | 54.96 | 16,281 | 0 | +0.1 % |
| 3 | stopped | base | 1000 | 56.24 | 57.37 | 57.89 | 61.1 | 54.76 | 16,271 | 0 |  |
| 3 | stopped | candidate | 1000 | 56.20 | 57.40 | 57.89 | 60.3 | 54.87 | 16,288 | 0 | +0.1 % |
| 3 | playing | base | 1000 | 56.17 | 57.47 | 58.55 | 71.7 | 54.85 | 16,255 | 0 |  |
| 3 | playing | candidate | 1000 | 56.36 | 57.76 | 62.75 | 70.1 | 55.13 | 16,215 | 0 | +0.5 % |
| 2 rerun | stopped | base | 1000 | 56.27 | 57.54 | 60.27 | 69.8 | 54.89 | 16,220 | 0 |  |
| 2 rerun | stopped | candidate | 960 | 56.64 | 57.80 | 58.70 | 61.5 | 55.14 | 16,407 | 0 | +0.4 % |

The headless frame cost is dominated by Skia drawing the full window. The policy is a handful of comparisons per move.

## Disposition

- **p95:** within 1 % of the base in five of six pairs. Pair 2 stopped was +3.5 %, below the 10 % trigger. No pair crossed the threshold, so nothing needed investigating under the protocol.
- **p99:** the candidate's pair 2 stopped run had one tail of 75.7 ms (max 116 ms). The base's pair 2 playing run had 62.4 ms. Neither repeated. Rerunning pair 2 stopped gave a candidate p99 of 58.7 ms against 60.3 ms for the base. This is treated as a one-off scheduling stall on a desktop machine, not a regression.
- **Allocations:** about 16.2–16.4 KB per move on both sides, within run-to-run noise. `Matches` takes a static lambda and allocates nothing.
- **Dropouts:** zero xruns in every run, stopped and playing.
- **Undo:** the harness undid until `CanUndo` was false after every gesture and did not count steps. One undo step per committed move and none for a cancelled one are covered by the headless checks in [group-move.md](group-move.md).

macOS release order (capture lost before release) is not part of these traces. The headless platform delivers release without a prior capture loss; see [group-move.md](group-move.md).

The candidate is accepted. The comparison ran on Windows only. macOS and Linux were not timed; their CI runs the functional checks.
