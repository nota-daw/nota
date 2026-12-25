<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Implementation tasks — Standalone Nota.Engine

[Extraction #1242](https://github.com/nota-daw/nota/issues/1242) · [Direct integration #1246](https://github.com/nota-daw/nota/issues/1246) · [Plan](plan.md) · [Validation](quickstart.md)

## Setup

- [x] T001 Record the current import/caller inventory and baseline verification for `src/managed/Nota.Infrastructure/Interop`, `src/managed/Nota.Application/Engine`, and external engine callers. Track wire layouts, thread/lifetime requirements and current app behavior by capability. (FR-002/003/007)
- [x] T002 Add `src/managed/Nota.Engine/Nota.Engine.csproj` to `Nota.sln`. Set up the first import-boundary and project-reference checks in `tests/Nota.SmokeTest/Program.cs` with a shrinking allowlist of legacy sources. (FR-001/006/007)

## Foundation

- [x] T003 Add private ABI bindings, managed runtime loading, process-wide setup and owned handles in `src/managed/Nota.Engine/`. Introduce the temporary single-handle compatibility bridge in `src/managed/Nota.Infrastructure/Interop/NotaEngine.cs`. (FR-001/004/006)

## US1 — Use the engine from a C# tool

A standalone client renders audible audio, reads transport and disposes resources with the engine as its sole managed Nota dependency.

- [x] T004 [US1] Create the independent consumer in `tests/Nota.Engine.SmokeTest/` from the [validation guide](quickstart.md), referencing only the engine library. (SC-001)
- [x] T005 [US1] Add transport, tracks, basic clips and offline render in `src/managed/Nota.Engine/`. Switch the corresponding production adapter calls in `src/managed/Nota.Infrastructure/Interop/NotaEngine*.cs` to these capabilities and run the standalone consumer and the adapter smoke tests. (FR-001/004/005)

## US2 — Keep working in the DAW during migration

The production adapter covers existing DAW features and a project/preset round trip preserves saved work.

- [x] T006 [US2] Move tracks/clips, mixer/routing, history and the remaining transport from `src/managed/Nota.Infrastructure/Interop/` into matching `src/managed/Nota.Engine/` capabilities. Cover reset/reorder/undo, slot addressing, note marshaling and offline buffers. (FR-002/003/004/005)
- [x] T007 [US2] Move session, recording/takes, automation and modulation from `src/managed/Nota.Infrastructure/Interop/` into `src/managed/Nota.Engine/`. Check snapshots and authoring-thread semantics. (FR-002/003/005)
- [x] T008 [US2] Move devices, parameter APIs, racks and plugin instance operations into `src/managed/Nota.Engine/`. Update `tests/Nota.Engine.SmokeTest/` for retained audio effect identity and explicitly positional nested operations. (FR-002/003/004)
- [x] T009 [US2] Move I/O, preview, audition, import, native export, diagnostics, media codecs and analysis into `src/managed/Nota.Engine/`. Replace direct imports in `src/managed/Nota.Infrastructure/Audio/NativeEncoder.cs` and `src/managed/Nota.Infrastructure/SampleStore/SampleLibraryIndex.cs`. Verify cancellation and cleanup. (FR-002/004/005)
- [x] T010 [US2] Move plugin catalog/scanner, host pumping and device enumeration into `src/managed/Nota.Engine/`. Relocate the app adapters from `src/managed/Nota.Infrastructure/Interop/DeviceServices.cs` and `PluginCatalog.cs` to their corresponding infrastructure feature folders and reconnect production consumers. (FR-002/003/006)
- [x] T011 [US2] Verify legacy project/preset round trips and shared-port regressions in `tests/Nota.SmokeTest/`. Verify lifetime edge cases in `tests/Nota.Engine.SmokeTest/`. (FR-003/004/005)

## US3 — Maintain one interop boundary

The migration inventory accounts for all consumed capabilities. A boundary check verifies the legacy folder is gone and the new managed dependency direction holds.

- [x] T012 [US3] Complete the adapter in `src/managed/Nota.Infrastructure/`, remove the temporary bridge and delete `src/managed/Nota.Infrastructure/Interop/`. Replace the allowlist with the final boundary checks in `tests/Nota.SmokeTest/Program.cs`. Reconcile every baseline import against its migrated operation or recorded replacement. (FR-002/007)
- [ ] T013 [US3] Verify solution build, independent client, and packaged native loading on the supported desktop matrix. Finalize placement guidance in `ARCHITECTURE.md`, `BUILD.md`, `AGENTS.md`, `CLAUDE.md` and `.claude/skills/nota-instrument/SKILL.md`, then run `scripts/sync-agent-skills.sh`. (FR-006/007)

## Final acceptance

- [ ] T014 Run the full build/smoke gates and Spec Kit convergence against `specs/129-managed-engine-library/` before submission. (SC-001–004)

## Dependencies and delivery

T001–T003 establish the baseline and ownership model. T004 can develop the independent test harness while T005 implements the API once the first-slice signatures are fixed. Ship the US1 slice first. US2 follows with separate buildable capability changes. Once a capability has a stable API, its tests and caller migration can proceed alongside work on the next capability in different files. US3 removes the bridge after US2 proves parity. Cross-platform verification for T013 can run concurrently once the final layout is in place.

## Migration checkpoint

- All 1,197 baseline imports are declared once in `src/managed/Nota.Engine/Interop/` and match exports in the macOS library. The `src/managed/Nota.Infrastructure/Interop/` directory is retired. Architecture smoke checks enforce the import location, private ABI types, and absence of friend assembly access.
- The standalone library exposes transport, track and clip editing, mixer meters, history, Session, recording, automation, modulation, device chains, audio/MIDI I/O, plug-in catalog/scan, preview, import, analysis and encoding. The standalone smoke client exercises offline editing/rendering, Session, retained effect identity, rack chains, auditions and a FLAC round trip.
- The app adapter uses the public `Nota.Engine` capability API and maps values to the application port. The application Aurora token remains opaque and identifies a detached managed wavetable, which releases its native resources through the library.
- The macOS arm64 build passed with `CI=true NOTA_UNIVERSAL_BINARY=OFF scripts/build.sh`, including the full application and standalone smoke tests, scanner scale and default-path tests. A separately published standalone client loaded the adjacent native runtime, and its missing-runtime check reported `nota_engine`.

## Phase 1: Convergence

- [ ] T015 Verify the standalone client and packaged native loader on Windows and Linux using the existing desktop CI build scripts and matching runtime files. Record the results against T013 before declaring convergence. (FR-006, SC-003; partial)

## Delivery B — US4: Use the public engine API throughout the DAW

### B1 — Inventory, parity and lifetime

- [x] T016 [US4] Link [#1246](https://github.com/nota-daw/nota/issues/1246) and inventory call sites in `src/managed/` and `tests/`, including DI registration, reflection proxies, static `NotaEngine` methods and wrapper-only value types. Record an owning capability or feature per operation. Extend parity fixtures and hot-path baselines in `tests/Nota.SmokeTest/` before replacing their adapter paths. (FR-008/009/010)
- [x] T017 [US4] Register and own one live `Nota.Engine.Engine` in `src/managed/Nota.App/App.axaml.cs`, initialize the data directory before construction, inject the same managed instance into the temporary adapter, and transfer disposal from `src/managed/Nota.Presentation/ViewModels/MainWindowViewModel.cs` to the composition root. Stop producers, drain or cancel app work, stop audio, tear down plugins, and dispose on the control thread. Verify shutdown and project replacement. (FR-009)

### B2 — Transport, authoring and mixer

- [x] T018 [US4] Migrate `src/managed/Nota.Presentation/ViewModels/TransportViewModel.cs`, `src/managed/Nota.Application/Editing/MixEdit.cs` and their desktop callers to `Transport`, `Mixer` and `EditHistory`. Preserve count-in, metronome, tempo automation, snapshots, undo gestures and zero-allocation fader updates. (FR-008/009)
- [x] T019 [US4] Migrate track, clip, Session and take editors in `src/managed/Nota.App/`, `src/managed/Nota.Presentation/` and `src/managed/Nota.Application/Editing/` to `TrackCollection`, `ClipCollection`, `Session`, `Recorder` and track routing/automation. Preserve selection, note payloads, take capture and edit restoration. Exercise `--engine-integration`, `--session-input`, `--session-launch`, `--session-to-arrangement` and `--automation-render` in `tests/Nota.SmokeTest/Program.cs`. (FR-008/009/010)

  - [x] Move Arrangement track commands, groups, record arm, take lanes and live capture previews to the managed engine.
  - [x] Move Session launch, clip commands, toolbar, grid and inspector to `Session` and `Recorder`.
  - [x] Move audio clip editing and sample drag, plus piano roll and Pattern note, expression, envelope and controller editing.
  - [x] Move audio input pickers and monitoring to `AudioIo` and `Track`.
  - [x] Move desktop MIDI input pickers, the port/channel editor and internal source selection.
  - [x] Move the Arrangement clip clipboard and cross-view paste commands.
  - [x] Move clip blocks, linked copy drags and drops onto new tracks to `TrackCollection`.
  - [x] Move Arrangement time mapping and the tempo axis to `Transport`.
  - [x] Move Arrangement range commands, fades at joins and section editing.
  - [x] Move Arrangement clip creation, trim, loop, link, and waveform editing to `ClipCollection`.
  - [x] Move Arrangement automation editors to `AutomationLanes` and `Mixer`.
  - [x] Move Arrangement's automation labels, ranges, live values, plugin parameter picker and Learn gesture to `Track` and `DeviceChain`. Read nested lane parameters from their rack capabilities.
  - [x] Remove the facade from Session track snapshots, cue switches, scene labels, and device-drop validation. Move Arrangement sends and mixer feedback to the public engine API.

### B2.5 — Dependency and target gate

- [x] T030 [US4] Add architecture checks for the narrow dependency rule: in DAW code, only the composition root and named multi-capability workflows may take `Engine`; new `IAudioEngine` references are rejected and the migration allowlist only shrinks. Treat `Engine` + `IAudioEngine` dual construction as transitional. Standalone callers keep `Engine` as their entry point. (FR-008/011/014; SC-007)
- [x] T031 [US4] Define the explicit device-edit target (engine owner, project generation, track/chain/device address) and prototype it on a nested Drum Rack and a plugin chain inside an instrument rack before T020. List every card, controller, MCP and preset call site that uses `RackEngineProxies`, proxy type checks or synthetic addresses. (FR-012; SC-008)

### B3 — Devices, Modular and controllers

- [x] T020 [US4] Replace the reflection and synthetic-address routing in `src/managed/Nota.Application/Engine/RackEngineProxies.cs`, `src/managed/Nota.App/DeviceCards/Rack/IRackAccess.cs`, and their device-card consumers with explicit effect, instrument, MIDI and rack-chain targets from T031. Reuse actual engine capabilities and move shared engine-shaped operations there only where they are missing. Cover nested devices, sidechains, mappings, editor windows and parameter reads/writes. (FR-008/009/012)

  - [x] Add hosted rack-effect parameter access through the C ABI and `DeviceEditTarget`. Verify VST3 parameter edits and stale-target rejection with the render probe.
  - [x] Bind rack effect parameters and bypass in Modular Global, and bind the compact rack effect controls, parameter windows and native editor launches to the displayed device identity.
  - [x] Bind MIDI effects in Instrument Racks and MIDI Effect Racks, and instruments in Instrument and nested Drum Racks, to their displayed device identity. Use these targets for Modular Global, compact parameter controls and generic parameter windows. Check removal, reorder, undo and project reset.
  - [x] Apply factory and user MIDI presets dropped into rack chains through the explicit target. Preserve legacy Chord, Length and Velocity parameter conversion and the undo group around the drop.
  - [x] Bind the Compressor, Auto Filter, Utility, Delay, Reverb, Auto Pan, Chorus, Flanger, Phaser, Crush, EQ-3, Forge, Valve and Vintage rack editors to the effect identity. Keep their parameter gestures, native readouts and sidechain keys. Bind MIDI Learn to the rack child's parameter in Instrument Racks and Audio Effect Racks.
  - [x] Apply factory and user built-in audio-effect presets through the rack child target. Preserve parameter defaults, the editor size and positional EQ-3 compatibility.
  - [x] Bind Auto Gain, Auto Shift, Beat Repeat, Ceiling, Chamber, Color, Dynamic EQ-8, EQ-8, Lens, Prism, Shutter, Vocoder and the generic parameter body to the rack effect target. Route EQ graphs, Match fitting, sidechain menus and waveform reads through the bound effect. Verify that stale graphs and sidechain menus reject writes after a same-kind replacement.
  - [x] Bind Strata and Rhythm voice effect editors to the chain effect target. Capture recorded Strata state from the selected chain and validate voice-effect identities after a reorder. Remove `RackChainDeviceEngineProxy`.
  - [x] Resolve MIDI Learn and controller values through explicit chain edit targets. Add nested Drum Rack and Rhythm voice effect mappings, and preserve the track and child position in `midimap.json`.

- [x] T021 [US4] Move the Modular size override from `src/managed/Nota.Application/Engine/CardSizeEngineProxy.cs` to explicit view state in the Modular/card feature under `src/managed/Nota.App/`. Migrate `GlobalDeviceAccess.cs` and `Controllers/ControlApplier.cs` to typed device targets. Verify Detail/Modular independence, device reorder and controller behavior in `tests/Nota.ModularUiTest/` and `tests/Nota.SmokeTest/`. (FR-008/009/012)

### B4 — Files, media and host services

- [x] T032 [US4] Introduce the application-owned project/preset document port used by T022. Map serialized DTOs to engine capabilities inside persistence; do not expose `Engine` to serialization code. (FR-015; SC-009)
- [x] T022 [US4] Migrate `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs` and `PresetService.cs` through the T032 boundary. Move sample-name and source provenance state out of `EngineAdapter/NotaEngine.Tracks.cs` to a project-owned app service and map saved identifiers at the persistence boundary. Use owned wavetables directly during Aurora restore and delete its token registry. Verify recovery, `.nota`/preset round-trips, nested routing and bundled or missing samples. (FR-008/009/010/015)
- [x] T023 [US4] Migrate `src/managed/Nota.App/MainWindow.AudioImport.cs`, `PreviewPlayer.cs`, `src/managed/Nota.Infrastructure/Audition/` and `Audio/AudioExporter.cs` to `AudioImport`, `AuditionRig`, `Preview` and render/encoder capabilities. Remove `IAudioImport` and `IAuditionRig` when their last callers migrate. Verify cancel/retry and state restoration after errors. (FR-008/009/010)
- [x] T024 [US4] Migrate plugin and device discovery in `src/managed/Nota.Infrastructure/Plugins/PluginCatalog.cs`, `Audio/DeviceServices.cs` and `src/managed/Nota.App/App.axaml.cs` to public `PluginHost`, `AudioIo`, `MidiIo` and `GamepadInput` APIs. Keep app scan, settings and UI policy with their owners. Remove pass-through classes and ports after confirming they have no independent role. Verify plugin pump cadence, fallback, port changes and queued loads. (FR-008/009/010)

### B5 — MCP, Assistant and Remote

- [x] T025 [US4] Migrate `src/managed/Nota.Mcp/EngineTools.cs`, `Tools/` and `Assistant/ToolExecutor.cs` to capability calls and existing app workflows. Keep editor dispatch, meaningful error responses, grouped undo and refresh. Run the normal MCP and Assistant smoke scenarios against the resulting engine path. (FR-008/009/010)
- [x] T026 [US4] Migrate `src/managed/Nota.Remote/RemoteHub.cs`, `RemoteParams.cs` and `RemoteMacros.cs` to engine capability reads/updates inside the existing queue and tick. Keep `src/managed/Nota.App/MainWindow.Remote.cs` responsible for desktop coordination. Verify protocol payloads, sequencing, shared MIDI input, reconnect and stale requests with `--remote` and existing MIDI smoke tests. (FR-008/009/010)

### B6 — Verification and deletion

- [x] T027 [US4] Migrate remaining test harnesses in `tests/Nota.SmokeTest/` and `tests/Nota.ModularUiTest/` to owned real engines for engine behavior or focused test doubles for app policy. Preserve assertions for errors, identities, lifetime and compatibility while migrating their inputs. (SC-005/006)
- [x] T028 [US4] Delete `src/managed/Nota.Infrastructure/EngineAdapter/`, `src/managed/Nota.Application/Engine/IAudioEngine.cs`, retired proxies, duplicated engine DTOs, forwarding APIs, legacy exceptions and DI or test registrations. Move surviving workflow and serialization types to their owning feature. Enforce retired symbol absence and the explicit reference graph in `tests/Nota.SmokeTest/EngineInteropBoundary.cs` and `Program.cs`. Update `ARCHITECTURE.md`, `AGENTS.md`, `CLAUDE.md` and `.claude/skills/nota-instrument/SKILL.md`, then sync the copies. (SC-005/007/008)
- [x] T033 [US4] Audit the behavioral documentation moved from `IAudioEngine` into capability objects. Verify thread affinity, control-thread serialization, tempo-automation no-ops, count-in, gesture/undo boundaries and absence/failure results are documented where they now live. (FR-013; SC-010)
- [ ] T029 [US4] Run the [direct integration verification](quickstart.md#direct-application-integration), all desktop build scripts and packaged runtime tests. Include the legacy fixture, gesture allocation and cancellation results, and run Spec Kit convergence against US4. (SC-005–010)

**Dependencies.** T016 → T017 → T030. T018 and T019 can then progress independently where they touch separate call sites. T031 precedes T020. T032 precedes T022. T020 unlocks T021 and the nested-device paths in T022, T025 and T026. T023 and T024 can run alongside B2/B3 after T017. T027 proceeds with each vertical slice and finishes once all consumers are migrated. T028 depends on T018–T027, and T033 depends on the migrated capability surface. T029 verifies the final deletion. T015 remains a separate extraction checkpoint.

### macOS arm64 verification

- `CI=true NOTA_UNIVERSAL_BINARY=OFF scripts/build.sh` passed the solution build, the standalone and application smoke suites, and the scanner checks. A published standalone client loaded the adjacent native libraries and reported `nota_engine` when they were absent.
- `--engine-adoption`, `--mixundo`, `--engine-integration`, `--session-input`, `--session-launch`, `--session-to-arrangement`, `--automation-render`, `--cue`, `--midi-routing`, `--hosted-automation` and the Modular UI suite passed. The warmed gesture allocated zero bytes across 1,000 changes. The device-target checks passed for the nested Drum Rack and VST3 bypass after reorder, undo and reset.
- `PluginCatalog` retains the DAW's display name and vendor normalization. The desktop uses `PluginHost` for the pump and scanner, and its gamepad UI receives `GamepadInput` and `MidiIo` from the composition root. The smoke suites covered pump cadence, output fallback, MIDI port changes and queued plugin loads.
- The T020 rack-effect slice passed the full macOS build script, `--hosted-automation`, `--racks`, `--rack-presets`, `--device-copy`, the Modular UI suite, and the native header, C ABI and C++ API tests. Strict compiler checks in the four native presets hit existing conversion diagnostics in `MidiNoteBook.h` and `MidiFanIn.h`. The conversion error also reproduced with `MidiNoteBook.h` from the branch's `HEAD`.
- The T020 MIDI and chain-instrument changes passed the full macOS build script. The final index validation also passed the standalone engine and Modular UI suites, `--racks`, `--rack-presets`, `--preset-state` and `--hosted-automation`. The checks cover stale targets after reorder or replacement, identity restoration on undo, project reset and legacy Chord preset recall.
- The T020 effect editor and preset changes passed the full macOS build script, standalone engine and Modular UI suites, `--rack-presets`, `--racks`, `--preset-state`, `--sidechain-parts`, `--controllers` and `--hosted-automation`. The regressions exercise sidechain shaping in a nested Drum Rack, the Utility card's learned parameter address and stale editor, and the factory and legacy EQ-3 preset paths.
- The additional T020 effect cards passed Modular UI, `--eq-analyzer`, `--eq-labels`, `--sidechain-parts`, `--vocoder`, `--color`, `--lens-sync` and `--rack-presets`. EQ-8 and Dynamic EQ-8 graph and menu tests cover edits to the bound rack child and rejection after a same-kind reorder. The first full macOS build lost its Nota Remote WebSocket. A focused Remote rerun and the repeated full macOS build passed.
- The T020 Strata and Rhythm effect targets, nested MIDI mappings and T019 Arrangement automation reads passed the full macOS build, Modular UI and the native header, C ABI and C++ tests. The standalone engine test read a recorded Strata layer and rejected actions after a chain reorder. Modular UI verified MIDI mapping round trips and the nested automation read. Its picker opened with 5,000 entries in 39 ms when run separately from the native builds.
- The targeted `--engine-integration`, `--session-input`, `--session-launch`, `--session-to-arrangement`, `--automation-render`, `--rack-presets`, `--controllers` and `--device-copy` runs also passed.
- T032 and T022 use the application project, preset and recovery ports with capability-based document capture and restore. `--bundle`, `--routing-freeze`, `--rack-presets`, `--preset-state`, `--template` and `--aurora-tables` passed. The full macOS build also exercised recovery. The focused checks cover legacy sample names, a rejected parent group, missing Aurora tables and byte-identical Aurora audio after reopen.
- T025 shares tool service registration between HTTP MCP and the Assistant. The Assistant model suite checked all 396 tool schemas and called `get_overview` over HTTP. It also checked undo, cancellation, a pending plug-in edit after reorder and a stem result after project replacement. The full suite exercised MCP WAV/FLAC export.
- The Sampler editor and slice-to-Drum-Rack export now use public capabilities. The Sampler slicing and Modular UI suites passed, including pad parameters, one-step undo and Gate/Trigger playback. `--cue` passed with the direct output and transport capabilities.
- The published arm64 standalone client passed with the adjacent native libraries and reported `nota_engine` when they were absent. The desktop publish contained the matching library and executable scanner. Native header, C ABI and C++ tests passed, with zero JUCE dynamic exports in the host and scanner. The strict `dev`, `dev-cpp`, `dev-asan` and Release engine object builds encountered the existing signedness errors in `MidiNoteBook.h` and `MidiFanIn.h`.
- The second full macOS build passed with a scratch data directory, including recovery, MCP, Remote, render-pool checks and the warmed mixer gesture at zero managed bytes. A focused audition run measured Mosaic Init over its 1,500 ms CPU limit. The full rerun passed the same audition checks, with a worst preset at 586 ms. All 12 native CTest targets and the scan-scale test against the published worker passed.
- The device insertion workflow and track palette provider now take the public track, mixer and history capabilities. The solution, `--palette`, `--preset-state`, `--engine-adoption`, `--sampler-slicing` and the full Modular UI suite passed after this change.
- A desktop launch exposed ambiguous constructor selection for `RecoveryService`. The composition root now binds it explicitly to the live project store and audio capability. A fresh macOS publish opened the app with scratch data and started the engine at 44,100 Hz.
- The desktop composition root no longer registers the application engine facade. The Modular UI suite and focused Session, controller, transport, tempo, meter, device sizing and mixer undo runs use the public capabilities for the migrated paths. The 1,000-value fader gesture still allocates zero managed bytes.
- The transport display test exercises the public snapshot and the architecture test checks the actual private 64-byte interop layout. Meter markers reach the grid from `Transport` and keep their original project fields through the persistence DTO. The legacy transport snapshot, card view overloads and mix gesture overload have been removed.
- T027 moved the remaining `Nota.SmokeTest/Program.cs` scenarios onto the public capabilities and removed the obsolete persistence test overloads. Tests that render a prefix now pass the frame count and sample-rate argument explicitly. The sampler fixtures pass project-owned sample provenance through save and reopen. The landing-rule undo tests verify the authored slot and the queued launch separately.
- The standalone engine and Modular UI suites passed on macOS arm64, along with `--take-landed`, `--global-routing`, `--automation-render`, `--engine-integration` and `--mixundo`. The 1,000-value fader gesture allocated zero managed bytes.
- The final T027 macOS arm64 build script passed the full application and standalone engine smoke suites and the scanner checks. It exercised the migrated CV links, rack sample presets, Drum Rack undo and Mosaic editor targets.
- Final T028/T033/T029 macOS arm64 verification: fixed missing `Nota.Engine` imports/aliases in `ControllerStrokeTests.cs`, `DeviceChainView.Move.cs`, `PianoRollView.Controllers.cs`, `MainWindow.DeviceMoves.cs`, `EqProCore.cs`, `ModularView.GlobalSidechain.cs`, and `PluginPreviewTests.cs`; updated `GlobalSidechainChecks.cs`, `GlobalRoutingChecks.cs`, and `Nota.ModularUiTest/Program.cs` for `SidechainKey` and immutable `MidiNote`; removed `Nota.Engine.SmokeTest` references from `EngineInteropBoundary.cs`, `BUILD.md`, `build.macos.sh`, `build-linux.sh`, and `build-win.ps1`; updated the 7 relocated entries in `LocalizationAllowList.txt` (ratchet unchanged at 3,138); and audited/restored behavioral XML documentation across `Nota.Engine` capabilities (T033).
- Passed after final edits on macOS arm64: `CI=true NOTA_UNIVERSAL_BINARY=OFF scripts/build.sh` (native build, `nota-scanner-selftest`, `Nota.sln` Release build, full `Nota.SmokeTest` including `--engine-boundary` and `--localization`, `--scan-scale`, `--default-scan-paths`, `--default-scan-paths-upgrade`), `--mixundo` (1,000-value fader gesture at 0 allocated bytes), `Nota.ModularUiTest` (full suite plus all 16 `--*` flagged scenarios), all 12 native CTest targets, `scripts/sync-agent-skills.sh --check`, and `Nota.App` Release publish layout (`libnota_engine.dylib` + 9 sibling `libnota_*.dylib` + `nota-scanworker`). Windows and Linux matrix verification (`T015` / `T013` / `T029`) remains for CI runners (`windows-2022`, `ubuntu-latest`).
