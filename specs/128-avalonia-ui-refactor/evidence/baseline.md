# Managed runner baseline · #1247 · 001

The production base is develop `8a27b5f50aca8cc6d115f61a18551f995d2b9ef1` with the specification-only commit `605550f1055311c25bfd6622fa33feee96010275`. The immutable path snapshot predates the scripting merge. Reconcile against the production base, not the old snapshot alone.

## Environment and workload

- macOS 26.6.2 arm64, .NET SDK 10.0.100, Release. Host architecture build with `NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh`. Scratch NOTA_DATA_DIR per process.
- Smoke uses its generated Session project (two instrument tracks, follow actions and slot properties, 120 BPM), saves a temporary .nota bundle and loads it into a second engine. No personal project or desktop preferences are used.
- Focused UI checks use the existing headless harness with its own viewport and fresh profile defaults. Physical monitor scale, hardware audio and gesture performance are outside this tooling package.
- Build native artifacts before --localization. The smoke executable reads the native engine version at startup. Build tests/Nota.ModularUiTest separately on this base before using --no-build.

## Checks before changing the solution

Release build, native CTest (59/59), scanner self-test and all six individual commands in the verification guide passed after building their prerequisites. Observed passing assertions by switch:

| Switch | Count |
|---|---:|
| --localization | 458 |
| --arrangement-clip-copy | 39 |
| --piano-roll-follow | 14 |
| --piano-roll-recording-drags | 4 |
| --piano-roll-viewport | 54 |
| --controller-redraw | 26 |

The baseline platform script exited 0. Full smoke, scan scale, default scan paths and upgrade checks passed.

## 002 · Preliminary macOS measurement

Two independent Release builds of a clean checkout of `c9b28c847cef1f61450169890490e9540d06c6a7` produced byte-identical JSON on macOS arm64, SDK 10.0.100, policy 1. SHA-256 was `72373f4b3ef0f301511a89bb13c22618e51aad60da62a530be6e60fc5d3e2cd8`. Each run used the candidate tool's compiler target, its own temporary output, and the pinned tree's projects and review registry. The desktop entry point was never run.

| Rule | Local observation | Comparison with the planning probe |
|---|---|---|
| SIZE | 44 types over 500 token lines | 43 previously. ScriptsPanel adds one at 545. MainWindow grew from 8,432 to 8,705 own lines. |
| FLOW | 256 members over 20 | 251 previously. Five new findings are CustomDeviceBody.Build, PreferencesWindow.CustomPicker, PatchBox.Editor, PatchEditor.Show and UserToolForm.RowFor. |
| COPY | 150 distinct fingerprints, 362 occurrences, 37 merged pairs | The number of distinct fingerprints matches the probe. A pair can cover many windows. |
| DEP | 1,563 source occurrences across 1,159 member/target keys | Includes 170 App.Services uses. The initial adapter list covers composition in App.OnFrameworkInitializationCompleted. Other proposed adapters still require review. |

The previous probe used `8cda905e` and default syntax settings. This run includes scripting, the evaluated Release symbols and generated files for binding. The MSBuild capture records direct project references before transitive expansion. The App project has five direct references, including Scripting. Application is available transitively.

### Reproduce

Build the candidate checker with `dotnet build tests/Nota.ArchitectureTests -c Release`. From a separate, clean checkout of the reference, invoke the absolute candidate DLL path with `dotnet <path-to-Nota.ArchitectureTests.dll> --bootstrap <full-reference-sha>`. Redirect stdout outside the checkout, repeat with a fresh capture and compare SHA-256. The tool rejects an incorrect SHA, a dirty checkout or an existing baseline. Bootstrap emits measurements only. Local diagnostics can use `--capture <new-directory>` followed by `--measure <directory>` with the same sources.

AC2 and AC3 use `dotnet run --project tests/Nota.ArchitectureTests -c Release -- --self-test`. Thirty-two controls passed, including alias resolution, nested partials, exact thresholds, duplicate ranges, missing inputs, exceptions, reviewed moves and final closure. Missing capture data and a mismatched bootstrap revision each returned 1. Final mode was exercised only on isolated fixtures.

An isolated local Git fixture based on `f4fc8d70` used the preliminary counts as synthetic Report ceilings. The offline `--check --base HEAD` run reused the NuGet cache, exited 0 and returned exactly the same report object. A reference without a snapshot exited 1. The local macOS host build passed all 59 CTest cases, the scanner self-test, both xUnit tests, smoke and scan path checks. The solution reported 38 warnings and zero errors.

## 002 · Integrated reference after #1248

Pinned develop at `8943e3d5ca8b34fc0ebf8db50dabad65cd495665`. Two fresh macOS arm64 builds with SDK 10.0.100 and policy 1 produced identical reports (SHA-256 `a25edd12141cf1cc7ad1cb265072af8fb97d102911cf04c5a53bf46ea42021e9`). All 37 checker controls passed, including the standalone Engine boundary. Bootstrap uses the candidate's registry for the nine files introduced before #1248 merged. It still measures the clean reference's tracked paths, compiler inputs and binaries. The registry now covers 534 files.

| Rule | Integrated macOS result |
|---|---|
| SIZE | 46 types over 500 own lines, including MainWindow (8,870) and ArrangementView (6,588) |
| FLOW | 260 members over 20 decisions including the initial point |
| COPY | 168 fingerprints, 397 occurrences, 38 merged pairs |
| DEP | 1,622 occurrences across 1,201 member/target keys, including 198 App.Services accesses |

Review of #1261 exposed eight previously missed target-typed constructor calls on the same revision. COPY now assigns each window to every affected type using Roslyn symbol names. The 38 physical pairs are unchanged. SIZE reports every contributing path so editing any partial invalidates a source-bound exception. Reports from the earlier checker at `bc66b254` are superseded.

The LILT and vibrato changes in #1257 and standalone Engine migration in #1258 changed the measured inputs. The dependency matrix now follows the assembly boundaries in EngineInteropBoundary.

## 002 · Initial Report snapshot for review

**AC1 · Reproducibility.** [Run 49249528352](https://github.com/nota-daw/nota/actions/runs/49249528352) used checker `88a9391c` from #1261 and the pinned `8943e3d5` reference above. Two independent captures per runner matched byte for byte. The three reports match after CRLF to LF normalization, including source locations, owner identities and merged copy ranges. There are no OS-specific limits.

| Runner | Raw first.json SHA-256 |
|---|---|
| ubuntu-24.04 | `a25edd12141cf1cc7ad1cb265072af8fb97d102911cf04c5a53bf46ea42021e9` |
| macos-26 | `a25edd12141cf1cc7ad1cb265072af8fb97d102911cf04c5a53bf46ea42021e9` |
| windows-2022 | `2f32fa75fa05f5d1345800f44946787f68c033a1d7615eeeda50cd190608d879` |

**Snapshot review.** For each report independently, group `Report.Findings` by exact `Key` and sum `Value` per group, as in `BaselinePolicy.Growth`. Sort keys ordinally. All three yield the same 1,902 limits (1,201 DEP, 46 SIZE, 260 FLOW and 395 COPY). COPY uses owner and fingerprint before display merging. [Baseline.json](../../../tests/Nota.ArchitectureTests/Baseline.json) has policy 1, mode Report and SHA-256 `567e35408bdd74ae3bc9888352a7847608e3a802bc9f38537156e697914cc456` with LF endings. No extra allowance, rename or exception was added. The five existing [adapter entries](../../../tests/Nota.ArchitectureTests/AllowedAdapters.json) are confined to service registration in `Nota.App.App.OnFrameworkInitializationCompleted()`.

**AC2 and AC3 · Controls.** The checker integrated at `91b028b8` passed 37 self-tests (exit 0). DEP caught aliases and target-typed construction. SIZE combined partials and invalidated a waiver after a second-file edit. FLOW distinguished 20 from 21. COPY rejected overlapping-only matches and retained every owner across type boundaries. Policy fixtures rejected widened limits, expired exceptions and missing inputs. Complete inventory fixtures passed both modes. Pending entries passed ordinary checks and failed final checks. Final mode ran only on fixtures.

**SC-001 and SC-002 · Integration.** On macOS arm64 with SDK 10.0.100, snapshot commit `a5c3fe29` on `91b028b8` passed offline `--check` (exit 0). Its entire parsed report matched the pinned CI report. Repeating `--bootstrap` on the clean snapshot commit returned 1 as required. The one-time workflow is removed with the snapshot in the same PR. Human review of the limits and adapter scope is required before merge. The ordinary CI scripts stay unchanged until package 003.

The macOS arm64 Release build used disposable data and `NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh`. The first smoke run failed the render-pool burst check with 7 late blocks in 50 ms (limit 4). The full retry without concurrent checks recorded 0 in that window and exited 0 with unchanged code and thresholds. All 60 native tests, both xUnit tests, smoke and scanner checks passed. All six focused switches from the verification guide passed separately. No new source files, dependencies, runtime behavior or user documentation changes were required.

Package 002 convergence at snapshot commit `a5c3fe29` with this evidence update covered 17 tasks, 2 requirements, 3 acceptance scenarios, 2 success criteria, 4 plan decisions and 10 constitution principles. Result **Converged** with no implementation gaps. Approval of the initial limits is a merge decision.
