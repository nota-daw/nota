<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Tasks

## Foundation

- [x] T001 Add typed metadata in `abi_pluginscanner.cpp`, `IPluginCatalog.cs` and the Infrastructure adapter.
- [x] T002 Cover availability, ordering, ambiguity and stale proposals in `PluginAvailabilityTests.cs`.

## Choose available plugins

- [x] T003 [US1] Persist disabled IDs and format priorities in `Settings.cs` and implement `PluginAvailability.cs`.
- [x] T004 [US1] Filter new-device choices through `BrowserViewModel.cs`, the rack and recent menus, and `PluginTools.cs`.
- [x] T005 [US1] Add the virtualized Settings table in `PreferencesWindow.PluginManagement.cs` and refresh through `PluginScan.cs`.

## Deactivate duplicates

- [x] T006 [US2] Add the priority editor, review and confirmation in `PreferencesWindow.PluginManagement.cs`.

## Preserve existing projects

- [x] T007 [US3] Verify typed metadata and project restore in `HostedPluginTests.cs` with the VST2 probe.

## Finish

- [x] T008 Update `CHANGELOG.md`, `FEATURES.md` and the English and Russian Settings manual pages.
- [x] T009 Run formatting, native and managed verification, and convergence.
- [x] T010 Keep the Settings page stationary at the catalogue and preview scroll limits in `PreferencesWindow.PluginManagement.cs` (FR-001).
- [x] T011 Warm up and repeat the complete warped split/undo cycle in `tests/perf/nota_perf.cpp` for the PR performance check.

## Verification

- macOS native build, C ABI, host, scanner and standalone headers passed. The
  development sanitizer build passed the host, scanner and header tests.
- Availability smoke cases and the real VST2 probe passed, including restoration
  with the original state and a relocated plug-in lookup.
- The headless Settings check exercised the checkbox, cancel and confirmation.
  It reached the last entry in an 80-item catalogue. English and Russian docs
  built and displayed the Studio Dark and Studio Light screenshots.
- An 80-entry headless mouse-wheel check confirmed that the Settings page stays at
  the same offset at either catalogue edge and scrolls outside the catalogue.
  The Release app build passed.
- The full macOS smoke test exceeded the existing render-pool timing thresholds.
  Scan scale, default paths and default path upgrade passed when run separately.
- `CI=true ./scripts/build.sh` passed on macOS with the repository's CI timing
  policy. It reported wall-clock budget misses for render-pool and Consort stress
  checks.
