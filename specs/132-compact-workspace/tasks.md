<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Tasks for #1273

## Phase 1 Scope and contracts
- [x] T001 Confirm acceptance and boundaries in specs/132-compact-workspace/spec.md and contracts/engine.md.

## Phase 2 Independent surfaces
- [x] T002 [P] [US1] Move the record mode control and share menu commands in src/managed/Nota.App/MainWindow.axaml and MainWindow.TransportOverflow.cs.
- [x] T003 [P] [US2] Merge MIDI commands in src/managed/Nota.App/ClipEditorView.cs and detail host, test docked and detached access.
- [x] T004 [P] [US3] Redesign src/managed/Nota.App/MainWindow.Metronome.cs and implement independent audition in src/managed/Nota.Engine/Transport.Metronome.cs and the native click renderer. Test position independence.
- [x] T005 [P] [US4] Expose per-thread CPU time in src/managed/Nota.Engine/EngineDiagnostics.cs and modules/c_abi, test counts and unavailable values.
- [x] T006 [P] [US4] Implement system counters in src/managed/Nota.Infrastructure/Logging/SystemUsage.cs and history in src/managed/Nota.App/DspHistory.cs.
- [x] T007 [US4] Connect src/managed/Nota.App/DspMonitor.cs to transport and overflow. Test history and monitor actions.

## Phase 3 Verification
- [x] T008 Run scripts/build-win.ps1, focused tests, format and compare changes with acceptance criteria.

## Verification notes

The Windows Release build passed all 60 native tests, 54 managed unit tests,
architecture enforcement, smoke, detail, piano roll and plug-in scan checks.
The focused workspace, MIDI toolbar and meter tests passed. The export timing
check varied between runs and passed unchanged on the final run.

The separate strict MSVC builds stopped at the existing C4251 diagnostic on
DynamicModule.h in all four presets, including dev-asan. No warning settings
were relaxed. The six modified native translation units passed the Clang
include cleaner. Headless checks covered all four monitor themes. Linux,
macOS and physical listening tests remain unverified.
