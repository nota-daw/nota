# 010 · Note stretch timing

[Spec](../slices/010-stretch/spec.md) · [Tasks](../slices/010-stretch/tasks.md) · [Evidence](stretch.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

This file covers T002 (base traces) and T008 (comparison), following the [performance protocol](../quickstart.md#performance-comparison).

## Setup

- **Builds:** the base is `088058ef` (develop). The candidate was built from the working tree that became `7ac06e7e`: `PianoRollView` and `StretchPolicy` are byte-for-byte those committed there. Both are Release builds. The native engine was built once and copied, so both sides use the same binary.
- **Machine:** AMD Ryzen 7 5700G, 8 GB RAM, Windows 10 x64, .NET SDK 10.0.404.
- **Instrumentation:** a temporary harness, identical in both builds and not committed. It ran the real `PianoRollView` in the headless Avalonia platform with Skia drawing, 1400 × 900. The original owners are two instrument tracks with eight-beat MIDI clips at beats 0 and 8, each holding 16 quarter-beat notes in its first four beats. The host writes each commit to the engine inside one undo group.
- **Gesture:** each gesture selects all 32 notes, the notes of both clips, and Alt-presses the last note's right edge. It then makes 40 pointer moves from three beats in to six beats out. The far moves pass the second clip's end, so the snapped edge searches the grid; every fourth move holds Shift (free). Odd gestures cancel with Esc, even gestures commit. Every commit is undone, so each gesture starts from the same project and clip lengths. Focus loss uses the same `CancelActiveDrag` call as Esc. It and the capture-loss order are covered by the headless check, not timed.
- **Measures:** time from a pointer move through the dispatcher pump and one rendered frame (frame), and the same up to the pump (input). Managed bytes allocated on the UI thread per move. The engine's xrun counter delta. The number of commits, which matched the number of committing gestures in every run.
- **Transport:** the stopped runs keep the audio device off. The playing runs start the device, loop bars 1–8 and play throughout with master volume at zero. Every playing run was still playing at its end.
- **Runs:** 30 s warm-up, then 60 s measured, about 900 moves and 22 gestures per run. Base and candidate alternate in three pairs, stopped and playing separately. Raw JSON lines stayed outside Git.

## Results

| Pair | Transport | Build | Frames | Gestures | Commits | p50 ms | p95 ms | p99 ms | Max ms | Input p95 ms | Bytes per frame | Xruns | p95 vs base |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | stopped | base | 920 | 23 | 12 | 63.04 | 66.04 | 72.88 | 86.6 | 63.12 | 169,076 | 0 |  |
| 1 | stopped | candidate | 880 | 22 | 11 | 62.11 | 64.48 | 65.89 | 77.0 | 61.84 | 168,574 | 0 | -2.4 % |
| 1 | playing | base | 920 | 23 | 12 | 61.26 | 63.66 | 64.52 | 73.5 | 61.12 | 168,688 | 0 |  |
| 1 | playing | candidate | 880 | 22 | 11 | 62.41 | 64.64 | 69.35 | 75.2 | 61.94 | 168,418 | 0 | +1.5 % |
| 2 | stopped | base | 920 | 23 | 12 | 61.45 | 63.80 | 64.70 | 78.9 | 61.20 | 168,895 | 0 |  |
| 2 | stopped | candidate | 920 | 23 | 12 | 60.89 | 63.43 | 64.33 | 68.8 | 61.00 | 168,380 | 0 | -0.6 % |
| 2 | playing | base | 920 | 23 | 12 | 60.99 | 63.79 | 65.24 | 74.9 | 61.16 | 168,648 | 0 |  |
| 2 | playing | candidate | 880 | 22 | 11 | 62.56 | 64.49 | 65.45 | 76.0 | 61.87 | 169,259 | 0 | +1.1 % |
| 3 | stopped | base | 880 | 22 | 11 | 61.71 | 64.61 | 81.34 | 191.0 | 61.86 | 168,857 | 0 |  |
| 3 | stopped | candidate | 880 | 22 | 11 | 61.48 | 64.27 | 71.56 | 160.0 | 61.75 | 168,647 | 0 | -0.5 % |
| 3 | playing | base | 920 | 23 | 12 | 61.46 | 64.30 | 67.28 | 77.0 | 61.57 | 168,560 | 0 |  |
| 3 | playing | candidate | 880 | 22 | 11 | 62.10 | 64.64 | 70.27 | 76.7 | 61.93 | 168,519 | 0 | +0.5 % |

Skia drawing the full window dominates the headless frame cost. Most of the roughly 169 KB allocated per move belongs to that redraw and the change notifications, on both sides.

## Disposition

- **p95:** within ±2.5 % of the base in all six pairs. No pair came near the 10 % trigger.
- **p99:** pair 3 stopped had a tail on both sides (base 81.3 ms, max 191 ms; candidate 71.6 ms, max 160 ms), in the same run window. No candidate tail repeated across pairs. This reads as a desktop scheduling stall, not a regression.
- **Allocations:** 168.4–169.3 KB per move on both sides, within run-to-run noise. The candidate allocates one `StretchNote` list per gesture and none per move.
- **Dropouts:** zero xruns in every run, stopped and playing.
- **Clip lengths and owners:** the harness reloads from the engine after every undo, and each commit rewrote both original clips only.

macOS release order is not part of these traces; see [stretch.md](stretch.md). The comparison ran on Windows only. macOS and Linux were not timed; their CI runs the functional checks.

The candidate is accepted.
