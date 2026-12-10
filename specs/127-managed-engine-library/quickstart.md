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

## Build gates

macOS and Linux run `scripts/build.sh`. Windows runs `scripts/build-win.ps1`. The platform recipes continue to build and copy the native sibling libraries and scanworker from the matching build output. Validate each packaged layout by starting the app and invoking plugin enumeration through the shipped scanner on the target OS and architecture. If any C ABI edit is needed, run the native header check, strict builds and sanitizer gates from [ARCHITECTURE.md](../../ARCHITECTURE.md) and format modified native sources with the repository clang-format config.
