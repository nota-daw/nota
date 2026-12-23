# Transport · #1247 · 019

Base c02dd03d2 (#1331), candidate 72e8b8a14. Before extraction MainWindowViewModel
owned both timers, each checking suspension, plus deferred driver restart.
TransportClocks now owns the 33 ms and 30 s timers and rejects queued ticks after
disposal. AudioDeviceChanges coalesces panel changes and restores polling even if
application fails. The existing VM retains the backend call, messages and events.
The shell inventory remains with 012.

## Verification

P1_ServiceAndAutosaveResumeOnceAfterRender passed on success and failure with fake
timers. P2_DeferUntilPanelClosesOnceAndRestoreClockAfterFailure passed with a failed
restart and a subsequent successful apply. The four launch-anchor assertions moved
from the default smoke runner to TransportPlaybackChecks.LaunchAnchor. Both runs
parked at beat 8, advanced to 8.372 and stopped back at 8. Existing
AudioFormatStatusTests and DropoutCounterTests passed in full smoke.
The macOS build passed 61 native tests, 212 managed cases, architectural checks,
headless suites, smoke and scanner checks. No Linux, Windows or physical ASIO test.

Retain TransportViewModel commands, TransportDisplayPosition interpolation and
MainWindow.Playhead's generation check for display callbacks. RecordPreview reads
the take on RecordingTick and clears its timing along with note state at stop.
AudioFormatStatus, DropoutCounter and the DSP views retain their distinct data and
drawing responsibilities. CueKey, metronome options, click cells and the toolbar
layout keep interaction and display in their existing owners. ClickPatternEditor
and BeatCell now live in ClickPatternEditor.cs. No new dependency, layout, saved
format or native change.

## Matched runs

Apple M4 Max, macOS 26.6.2, .NET 10 Release. Two instruments, a C4 MIDI clip,
alternating selected tracks, repeated master export, and in playback mode a
recorded E4 note followed by stop. Use 512-frame simulated device callbacks.
Identical temporary Avalonia dispatcher pump with 10 ms sleeps, 30 s warm-up
and 60 s sampling per process. Aggregate operation and callback counts include
warm-up. Intervals are UI pump intervals, not physical display refresh. Allocations
are the process managed byte delta. No physical listening test. Some runs overlapped
builds. Use paired results to check for sustained changes.

| State | Pair | Build | Operations | Samples | p50 ms | p95 ms | p99 ms | Bytes | Xruns |
|---|---|---|---|---|---|---|---|---|---|
| stop | 1 | base | 90 | 4941 | 12.46 | 12.55 | 23.16 | 140514928 | 0 |
| stop | 1 | candidate | 90 | 4901 | 12.51 | 13.88 | 19.68 | 140507312 | 0 |
| stop | 2 | base | 90 | 4224 | 15.01 | 15.03 | 20.43 | 141137184 | 0 |
| stop | 2 | candidate | 90 | 4439 | 13.77 | 15.03 | 18.44 | 140387912 | 0 |
| stop | 3 | base | 90 | 4449 | 13.60 | 15.03 | 19.86 | 140522784 | 0 |
| stop | 3 | candidate | 90 | 4767 | 12.51 | 15.01 | 19.28 | 143561312 | 0 |
| play | 1 | base | 90 | 4879 | 12.53 | 13.26 | 20.26 | 141568232 | 0 |
| play | 1 | candidate | 90 | 4859 | 12.53 | 13.88 | 19.63 | 141613488 | 0 |
| play | 2 | base | 90 | 4830 | 12.52 | 12.58 | 17.90 | 141499056 | 0 |
| play | 2 | candidate | 90 | 4926 | 12.50 | 12.56 | 17.28 | 141555200 | 0 |
| play | 3 | base | 90 | 4667 | 12.51 | 15.03 | 17.46 | 141580768 | 0 |
| play | 3 | candidate | 90 | 4892 | 12.51 | 12.59 | 17.46 | 141607120 | 0 |

Zero xruns and zero PlayheadUpdated callbacks while suspended in every run.
The playing runs recorded 29–30 recording callbacks each. Only the first stopped
pair exceeded 10% p95 growth, with no recurring increase in the other pairs.
No sustained p99 regression. Headless scheduling does not measure hardware latency.
Full platform build passed. Converged for this package.
