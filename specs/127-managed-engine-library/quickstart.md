<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation validation

## Independent client

Add a minimal executable under `tests/Nota.Engine.SmokeTest` with only a project reference to `Nota.Engine`. Stage the matching native library set using the build's existing native directory inputs. The test should run with an empty scratch data directory and without opening physical devices. Create an engine and instrument track, add notes to an arrangement clip, start transport and render into a caller-owned buffer. Assert non-silent finite audio and advancing position, then dispose. Run it alongside the existing smoke executable on macOS, Windows and Linux. Exercise a missing or wrong-architecture native library to verify the loader error keeps actionable diagnostics.

## Compatibility and failure cases

- Run the existing smoke, scanner, UI, MCP and Remote paths through the production adapter. Exercise app bootstrap, preview, scanworker placement and loading from the packaged layout in each desktop CI build.
- Open representative older `.nota` projects and presets, save and reopen. Check note expression, articulation, mute, meter markers, linked/warped clips, nested devices and automation. Compare persisted schema/IDs as well as playback.
- Verify track reset with a recycled ID, delete and undo, effect reorder, and positional clip/scene operations. Verify calling a disposed engine or cancelled import/audition job and a worker operation racing disposal. Assert no different object is edited and each owned resource is released once.
- Check the final migration inventory for complete entry point coverage and verify the import/source and project-reference boundaries in the smoke architecture checks. Verify snapshot cadence, buffer reuse and allocation behavior on the existing hot managed poll/render paths.

## Build gates

macOS and Linux run `scripts/build.sh`. Windows runs `scripts/build-win.ps1`. The platform recipes continue to build and copy the native sibling libraries and scanworker from the matching build output. Validate each packaged layout by starting the app and invoking plugin enumeration through the shipped scanner on the target OS and architecture. If any C ABI edit is needed, run the native header check, strict builds and sanitizer gates from [ARCHITECTURE.md](../../ARCHITECTURE.md) and format modified native sources with the repository clang-format config.
