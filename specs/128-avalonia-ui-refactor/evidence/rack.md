# 027 · Resolve rack macro paths and drum pads independently of rendering

Base 8be97d66a, implementation fbd4a1bbc. macOS 26.6.2 arm64, Apple M4 Max, .NET 10.0.100.

MacroPanel and RackCardView repeated the receiver comparison. Drum controls
searched the current access object for the trigger note and ordered loaded pads.

- SC-001 · RackTests.OnlyTheSelectedPathMatches distinguishes chain, device,
  parameter and optional macro. RebuildResolvesTheCurrentNote checks removal,
  shifted indices, an empty slot and reuse of a note. RackNestingTests duplicates
  a nested kit and checks that only the chosen kit responds to the macro. Replacing
  a deleted kick then tuning by note leaves the shifted snare and sibling untouched.
- SC-002 · MacroTarget owns matching within the IRackAccess instance supplied by
  the card. The parameter chip matches any macro, while MacroPanel also compares
  the macro number. PadLookup reads the current trigger notes on each rebuild or
  drop. Rack access adapters and bound engine targets retain rack identity. Chain
  rows, zones, tabs and the right panel retain input and rendering. Clipboard,
  SoundFont, pad parameter and key helpers own separate data and edit operations.

Keep --racks for the real nested instrument, existing stale-target checks, playback
and Undo. It passed on the base and with the two added nested rack checks.

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50819651350) passed on Linux. At review time the remaining jobs were Windows in progress, macOS queued.

Local macOS passed native and unit tests. The headless detail-selection process reported a mutex error during teardown after the assertions passed. The focused rerun exited 0 with the same diagnostic. All 17 remaining headless routes and the --racks smoke suite passed separately. The universal base build failed in FLAC NEON for x86_64. Concurrent builds also exceeded the Fusion timing budget. No timing limits changed.

The changed-file architecture check passed. No duplicate inline runner scenario
was removed. Source headers checked. No new dependencies, user-facing changes,
saved data, native engine or ABI changes.
