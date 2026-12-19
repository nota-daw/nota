# Render ownership · #1247 · 018

## Before and after

Base 79e02bd3f paired TryBeginRenderAsync and EndRender by hand at five call
sites. ExportWindow supplies options. MainWindow.Files handles both master and
stem export. The same reservation is used for single and batch Freeze,
LiveFreeze and Paste Bounced. The separate AI stem separator in MainWindow.Stems
operates on copied audio and already disposes its result in a finally block.
It does not need to stop the playback clock. MainWindow.Progress keeps dialog
lifetime and UI progress in the view. FreezeEntry, FreezeLink, LinkDto and
LinkState remain data for menu and link restoration.

Candidate fb9207240 uses RenderGate and an idempotent lease across all five
paths. The gate reserves before plug-in settlement, then suppresses the service
and autosave clocks together. The two MainWindowViewModel timer callbacks still
read SuspendEnginePolling. Only the reservation that entered can release it.
The main window's size ceiling falls from 8723 to 8721.

- R1_ReserveBeforeSettlingAndSuspendOnlyDuringRender checks settlement, rejection
  of concurrent renders, suspension and the shutdown wait.
- R2_FailedOrCancelledRenderReleasesOnlyItsOwnReservation exercises a failure and
  cancellation, then attempts a second release during the next render.
- R2_FailureBeforeTheDialogOpensReleasesTheReservation checks settlement failure.

All four cases passed on macOS. No existing unit or headless case exercised
this reservation. Keep the smoke export, routing freeze and audio parity checks
on the engine. No new UI, translation, dependency, audio callback or saved format.

## Timing protocol

Apple M4 Max, macOS 26.6.2, .NET 10.0.100 Release. Identical temporary headless
Avalonia harness with an instrument playing a four-beat clip, one C4 note.
Alternate 48 kHz PCM16 master export and track freeze/unfreeze each second.
Each process warms up for 30 seconds then samples 60 seconds. The operation count
includes warm-up. Measure dispatcher pump intervals with a 10 ms sleep, total
managed allocation delta in bytes and engine XrunCount delta. Playing runs use
512-frame device simulation. No physical audio output or listening test.
These intervals measure UI service responsiveness, not physical display refresh.

| State | Pair | Build | Operations | Samples | p50 ms | p95 ms | p99 ms | Bytes | Xruns |
|---|---|---|---|---|---|---|---|---|---|
| stop | 1 | base | 90 | 4991 | 12.41 | 12.56 | 15.88 | 7437832 | 0 |
| stop | 1 | candidate | 90 | 4906 | 12.51 | 13.71 | 17.70 | 7503376 | 0 |
| stop | 2 | base | 90 | 4889 | 12.51 | 12.56 | 15.98 | 7487288 | 0 |
| stop | 2 | candidate | 90 | 5033 | 12.28 | 12.53 | 13.69 | 7506144 | 0 |
| stop | 3 | base | 90 | 5025 | 12.28 | 12.54 | 14.46 | 7456440 | 0 |
| stop | 3 | candidate | 90 | 4995 | 12.33 | 12.55 | 15.93 | 7519736 | 0 |
| play | 1 | base | 90 | 4981 | 12.32 | 12.63 | 16.05 | 7527736 | 0 |
| play | 1 | candidate | 90 | 4974 | 12.32 | 12.66 | 17.30 | 7598760 | 0 |
| play | 2 | base | 90 | 4955 | 12.52 | 12.62 | 15.24 | 7492224 | 0 |
| play | 2 | candidate | 90 | 4968 | 12.46 | 12.63 | 15.66 | 7521280 | 0 |
| play | 3 | base | 90 | 4979 | 12.37 | 12.63 | 16.92 | 7526408 | 0 |
| play | 3 | candidate | 90 | 4965 | 12.46 | 12.63 | 16.87 | 7534128 | 0 |

All runs completed 90 operations. No new xruns or sustained p95 regression.
The first stopped candidate overlapped a build. Later pairs include the quieter
runs. Use the table for dispersion, not as an isolated CPU benchmark.

## Verification

On macOS the platform build passed all 61 native tests, 209 managed cases,
the architecture self-test and enforcement, and the headless checks. Smoke
passed VST3 deadlines (0/100) but failed overload timing (104/4125 late and
15 in 50 ms). The same two checks failed on base. T008 remains open.
No Windows or Linux build was run locally.
