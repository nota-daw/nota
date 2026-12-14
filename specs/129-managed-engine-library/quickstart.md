<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation validation

## Independent client

Run `dotnet run --project tests/Nota.Engine.SmokeTest -c Release` after building the native runtime. The project references only `Nota.Engine` and copies the shared libraries from `NotaNativeDir`, which defaults to the standard native build folder. The test opens an empty scratch data directory, creates an instrument track and notes, starts transport and renders into a caller-owned buffer without opening a device. It checks finite audible output, transport snapshots, project reset and disposal. The desktop build scripts run it alongside `Nota.SmokeTest`.

For loader error checks, run the managed test output from a scratch directory with the native runtime absent or built for a different architecture. Confirm that the exception names the library or path it could not load.

## Compatibility and failure cases

- Run the existing smoke, scanner, UI, MCP and Remote paths through the production adapter. Exercise app bootstrap, preview, scanworker placement and loading from the packaged layout in each desktop CI build.
- Open representative older `.nota` projects and presets, save and reopen. Check note expression, articulation, mute, meter markers, linked/warped clips, nested devices and automation. Compare persisted schema/IDs as well as playback.
- Verify track reset with a recycled ID, delete and undo, effect reorder, and positional clip/scene operations. Verify calling a disposed engine or cancelled import/audition job and a worker operation racing disposal. Assert no different object is edited and each owned resource is released once.
- Check the final migration inventory for complete entry point coverage and verify the import/source and project-reference boundaries in the smoke architecture checks. Verify snapshot cadence, buffer reuse and allocation behavior on the existing hot managed poll/render paths.
- Exercise a nested Drum Rack and a plugin chain inside an instrument rack through the explicit device target. Verify reorder, delete/undo, preset restore and a stale target after project replacement.
- Audit the migrated capability objects against the retired interface documentation for thread, count-in, tempo-automation, gesture/undo and absence/failure semantics.

## Build gates

macOS and Linux run `scripts/build.sh`. Windows runs `scripts/build-win.ps1`. The platform recipes continue to build and copy the native sibling libraries and scanworker from the matching build output. Validate each packaged layout by starting the app and invoking plugin enumeration through the shipped scanner on the target OS and architecture. If any C ABI edit is needed, run the native header check, strict builds and sanitizer gates from [ARCHITECTURE.md](../../ARCHITECTURE.md) and format modified native sources with the repository clang-format config.

## Direct application integration

Build the matching native runtime first. Run the existing smoke entry point with `dotnet run --project tests/Nota.SmokeTest -c Release -- <flag>` for each group during its slice. Run the full suite, `Nota.ModularUiTest`, the standalone client and the packaged application on their supported platforms before closing the cutover.

| Flags or scenario | Acceptance |
| --- | --- |
| `--engine-integration`, `--mixundo`, `--session-input`, `--session-launch`, `--session-to-arrangement`, `--automation-render` | Current transport and editing behavior, undo groups and take capture are preserved. The warmed 1,000-value fader gesture reports zero managed bytes. Snapshot and telemetry paths retain existing buffer reuse. |
| `--racks`, `--device-copy`, `--device-group`, `--rack-presets`, `--aurora-tables` and the Modular UI suite | Deeply nested targets, device reorders, plugin controls, preset restore and independent Modular sizing behave as before. |
| `--audition` and full-suite export/project scenarios | Legacy `.nota` and preset fixtures round-trip. Failure or cancellation preserves the expected app state. Import, encoder and audition handles are disposed once. |
| `--remote` and full-suite MCP/Assistant scenarios | The command schema, responses, refresh, undo, shared inputs and reconnect behavior remain compatible. Queued edits across project replacement or target reorder safely resolve the intended target or reject the request. |
| Dependency and target audit | Every `IAudioEngine`/`Engine` dependency is in the composition root or a named multi-capability workflow; the allowlist is empty at cutover. Device cards, racks, controllers and persistence use the explicit target or document boundary; source checks find no engine reflection proxies, proxy type checks or synthetic-address arithmetic. |
| Final source and assembly audit | `EngineAdapter` is gone. Retired symbols and aliases are absent in source and emitted managed assemblies. The direct dependency graph and private C ABI imports pass the architecture checks. |
