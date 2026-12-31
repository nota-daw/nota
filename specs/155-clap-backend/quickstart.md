<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Validation guide for the implementation

Run after the planned probe and backends exist. Use the prerequisites in [BUILD.md](../../BUILD.md), a writable disposable profile and a desktop session for editor checks. The probe must be built from source. No installed commercial plug-ins are required for automated tests.

## Build and isolate

From the repository root on macOS or Linux, use a fresh shell.

```sh
export NOTA_DATA_DIR="$(mktemp -d)"
(
  cd src/native/nota.engine
  cmake --preset dev -DNOTA_BUILD_RENDER_PROBE=ON
  cmake --build --preset dev
  ctest --no-tests=error --test-dir build-dev --output-on-failure -R 'pluginscanner|pluginhost|c_abi|headers_compile'
)
./scripts/build.sh
```

On Windows run the equivalent CMake commands from the native root and `pwsh scripts/build-win.ps1` from the repository root. Check that the real probe cases ran and that zero matches cannot count as success. Repeat the native suite under `dev-asan`. Check the compile commands and symbol dependencies of both private CLAP targets and the probe independently of the final multi-format libraries.

## Acceptance matrix

| Test | Procedure | Expected |
| --- | --- | --- |
| US1 / SC-01 | Put the probe and a copy in different roots. Add a separate worker-only crashing candidate. Scan twice, reverse completion order and reload the catalog. | Both products appear once. Root order selects the same copy. Failure is isolated and cached. |
| US1 / FR-01–03 | Test OS defaults, CLAP_PATH, removed roots, restore, folder-only scan, update in place, hidden CLAP and same-name VST3. | Correct format and ID, unaffected other roots, no stale sibling. Disabled devices still load in saved projects. |
| US1 / SC-02 | At 44.1 and 48 kHz send note and gain changes at 0, 1, 63 and 64 across successive quanta. Compare dry and delayed impulse peaks before and after a 17 to 113 sample delay change, live and offline. | Zero relative sample error after PDC. No extra quantum. Note-off, bypass, tails and wake work. |
| US1 / FR-08 | Trigger callback, process, restart and removal under load, with and without transport. Force activation, process and event overflow failures. | Correct roles and teardown order, zero host allocations or waits on audio, no stuck note or stale callback. |
| US2 / SC-03 | Save two distinct patches and a stepped lane. Relocate the binary, reverse parameter order and reopen. Remove one parameter, then try the original project with the product missing. | Deterministic output matches before removing the parameter. Missing lane stays inert. Missing product warns. Reopen the original after reinstalling. |
| US2 / FR-05–06 | Duplicate, turn tracks off and on, inject short stream reads/writes, rejected state, inactive edits and active flushes. | No shared state, false success, overlapping flush or feedback loop. |
| US3 / SC-04 | Open, resize, hide and close ten times. Edit stopped and recording. Delete while open. Repeat with failed attachment and without GUI. | One gesture per edit, no leaked window, stale user data or stuck awake flag. Audio remains available. |
| All / SC-05 | Run full builds, perf, VST2/VST3 and macOS AU regressions. Use an installed CLAP synth and effect on each available desktop. | Record actual OS, plug-in version, editor API, block size, results and any missing coverage. |

## Desktop check

Run `dotnet run --project src/managed/Nota.App` after the matching platform build. Add the generated probe directory in Settings → Plug-ins → CLAP. Rescan, insert the instrument and effect, record an edit and reopen the saved project. Check Cocoa, Win32, X11 and a Wayland session with XWayland. Capture settings, browser, device, editor and automation states for review. Keep destructive scanner fixtures out of the desktop's normal search paths.
