# Imports · #1247 · 017

Base 79e02bd3f, macOS 26.6.2, Apple M4 Max, .NET 10.0.100.

The browser, file picker and Arrangement drop start audio decode in MainWindow.AudioImport.
The window owns shutdown, project identity, placeholder updates, warp and key matching.
ArrangementView.Imports draws the pending row. Browser activation and Arrangement and
Session drops use MainWindow.MidiImport. MidiFileReader supplies part offsets and a
shared bar-rounded duration. MainWindow.Convert maps frames to displayed beats.
Paste Bounced captures the playhead before rendering. Both use the modal progress
overload without a Cancel button.

## SC-001 · Before and after

A new headless switch, `--imports`, exercises MainWindow against a stopped engine in
a scratch profile. No existing headless or unit suite covered import cancellation across
projects. The default SmokeTest import cases stay in place for native decode, peak
tables, placement, streaming and playback parity. These exercise a different boundary.

- **I1**. Drop the same 96 PPQ MIDI file at 2.25 and 10.25. Both clips span four
  beats with a note starting half a beat in and lasting a beat. A one-second mono
  48 kHz WAV starts at 3.5 and leaves no placeholder. All three checks passed before
  and after. Unit cases cover the displayed length, fallback duration, source frame
  mapping, loop preference, long takes, one-shots and unindexed samples.
- **I2**. Start a new-track WAV import and replace the graph before pumping its
  continuation. On 79e02bd3f the track survived and the placeholder cleared, but
  “Import of take.wav cancelled” replaced “New project”. Fix 5000fe389 gates
  completion messages by project and includes the reproducer. The status now
  survives. Stopping an owned and a borrowed import together preserved the borrowed
  track, removed the temporary one and cleared both placeholders before and after.
  The additional shutdown check on ab9ba2da0 rejects a subsequent MIDI drop.

## SC-002 · Ownership on ab9ba2da0

| Path | Owner and verification |
|---|---|
| MainWindow.AudioImport, Files and Recovery | ImportSession drains workers on shutdown and changes project identity on New/Open. AudioTarget gates progress, placement and cleanup. I2 covers replacement, deletion, late ticks, shutdown and ownership. ImportTick stays a waveform payload for ArrangementView. |
| MainWindow.Dnd and Browser | Retain routing, selection and refresh. I1 drives the Arrangement handler. |
| MainWindow.MidiImport | ImportSession controls admission for Arrangement and Session. The synchronous history groups and MidiFileReader timing stay intact. I1 checks note timing and I2 checks shutdown. |
| MainWindow.Convert | ImportTiming owns displayed duration and frame scaling for slice, drums, melody and harmony. I1_ConversionUsesDisplayedLengthOrSourceDuration checks the mapping. Model transcription keeps its existing duration input. |
| MainWindow.PasteBounced | Retain the existing render guard and capture of the insertion beat before render. No placeholder or cancellable import is involved. Reviewed by inspection. |

Run `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~ImportsTests`
and `dotnet run --project tests/Nota.ModularUiTest -c Release -- --imports`.
The 13 unit cases and seven headless checks passed. All three platform scripts
register the switch. The MainWindow ceiling falls from 8723 to 8693 and
RunAudioImportAsync falls below the FLOW reporting threshold. No new exceptions,
dependencies, user commands, strings, saved data, native or audio-thread changes.
The status correction is in CHANGELOG.md.

## Verification · ab9ba2da0

macOS universal Release passed 61 native tests, 218 managed cases, architecture
self-tests and enforcement (1581 keys, zero over limit), all platform headless
switches and the separate localization check. The three plugin scan checks passed
separately after the build stopped at smoke. Linux and Windows were not run.

The full smoke runner failed the same three render pool checks on the base and
candidate. The default import playback comparison had zero maximum difference on
both. The base run overlapped compilation. The candidate was also retried separately.

| Run | Four VST3 jobs, missed out of 100 | Overloaded, late out of 4125 | Worst 50 ms burst |
|---|---:|---:|---:|
| Limit | 1 | 41 | 4 |
| Base | 4 | 409 | 13 |
| Candidate | 7 | 81 | 7 |
| Candidate, isolated --perf | 0 | 145 | 11 |
| Candidate, repeat full smoke | 44 | 312 | 15 |

Convergence review covered two functional requirements, two acceptance cases,
two success criteria, five seed paths, six tasks and ten constitution principles.
One outstanding verification gap remains under T006. No performance threshold was
changed. Run the full platform build on an idle host before submission.
