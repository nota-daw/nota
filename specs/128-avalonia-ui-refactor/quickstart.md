# Verification guide · #1247

Use a clean checkout, a supported .NET 10 SDK and the native build prerequisites in [BUILD.md](../../BUILD.md). Work from the repository root. Use disposable data and a copy of the project. Record the base and candidate commits, OS, SDK, hardware and settings. Keep original user projects and profile data untouched.

## Select one package

Choose a directory from the [delivery map](tasks.md). Use this example from the repository root and change the last path segment for each subsequent package.

~~~sh
export SPECIFY_FEATURE_DIRECTORY=specs/128-avalonia-ui-refactor/slices/001-runners
bash .specify/scripts/bash/check-prerequisites.sh --json --require-spec --require-tasks --include-tasks
~~~

Confirm FEATURE_DIR before running Spec Kit. The default script persists the selection locally. Keep the same directory through analyze, implement and converge. Accept a PR only when that package reports Converged. For final program review set SPECIFY_FEATURE_DIRECTORY to specs/128-avalonia-ui-refactor and repeat the check. Never run the umbrella task list as a production migration.

## Existing checks

On macOS and Linux run `./scripts/build.sh`. On Windows run `pwsh scripts/build-win.ps1`. Require a successful native and managed build and smoke result. After the platform build, focused checks include:

~~~sh
dotnet run --project tests/Nota.SmokeTest -c Release -- --localization
dotnet run --project tests/Nota.ModularUiTest -c Release -- --arrangement-clip-copy
dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-follow
dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-recording-drags
dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-viewport
dotnet run --project tests/Nota.ModularUiTest -c Release -- --controller-redraw
~~~

Run switches separately. These existing checks supplement the [workflow cases](contracts/workflows.md). They do not cover all new decisions. The localization route includes existing design and assembly checks. Keep the full smoke path.

## New checks after stage 0

Run the xUnit suite and architecture self-test from the repository root.

~~~sh
dotnet build Nota.sln -c Release
dotnet test tests/Nota.UnitTests -c Release --no-build
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --self-test
~~~

Expect exit 0. Use `--list-tests` for discovery or `--filter FullyQualifiedName=Nota.UnitTests.PianoRowMapTests.FoldKeepsUsedPitch` to select one xUnit test. A filter matching zero cases must fail.

From package 002, also run `dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check` with the inputs required by that stage. The self-test must prove the negative fixtures in [quality.md](contracts/quality.md) are rejected with correct rule IDs and locations. In CI compare the baseline against the target merge base. The three platform scripts run xUnit after the solution build and before smoke. Add architecture checks alongside it at the CI report stage. Retain existing checks in .github/workflows/ci.yml and platform-specific builds. A passing solution build by itself is insufficient.

For packages 005–063 use the [existing test review](delivery.md#existing-test-review) before and after each extraction. Run the old switch on the base, list the replacement xUnit cases and run the selected tests. For example, use `dotnet test tests/Nota.UnitTests -c Release --no-build --filter FullyQualifiedName~PianoRowMapTests` for row mapping. Re-run the retained switch and its default suite after removing duplicate assertions. Compare the actual outcomes and side effects even when one legacy case becomes several theory rows.

During moves verify linked Compile paths in Nota.SmokeTest.csproj, DesignTokenCheck source paths, localization allowlists and reflection-based calls in Nota.ModularUiTest, including MergeLinkedNoteEdits and RestorePreviewNotes. Update paths atomically. Never suppress a check to make a move pass.

## New gesture check after the stretch package

~~~sh
dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-stretch
~~~

Require a named G3 summary, positive executed count and zero failures. The dedicated switch must dispatch only the registered cases and return nonzero on failure or zero cases. Run it separately in all platform scripts. Keep existing switches.

## Desktop comparison

Launch with `dotnet run --project src/managed/Nota.App -c Release` after the platform build. Set NOTA_DATA_DIR to a fresh temporary directory for each run. Prepare two MIDI tracks with overlapping selections, an audio track, a group with linked partners, filled and empty Session slots, two indexed samples and both pilot devices. Save a copy before editing. Compare the same project on the base and candidate.

| Pass | Evidence |
|---|---|
| D1–D6 | Record visible tab, hidden editor target, selected track, focus and resulting edit. Dock and undock once. |
| B1–B4 | Direct first-request clear is model-only. On desktop replace an existing anchor and clear its chip. Verify repeated search, empty feedback, tree replacement and successful reveal. Exercise failed reveal in a controlled test. |
| A1–A2 | Count writes in a fake service. Verify appearance, external menu changes, reopen and skin preview on applicable platforms. |
| T1–T2 | Compare six pages, extras and undo history under Studio Dark, Studio Light, Ember Graphite and Ember Paper. |
| G1–G3 | Record positions, lengths, owners and undo state after release and cancellation. Verify macOS button-up and focus loss separately. |
| Remaining areas | For each inventory decision provide a normal case, relevant failure or lifecycle case, owner, test ID, actual outcome and reviewer disposition. |

## Performance comparison

For gestures, meters, playhead and polling changes use the same Release configuration, machine, display refresh, window scale, project zoom, output device, sample rate and buffer size. Keep repeatable input timings and avoid unrelated workloads.

1. Warm up for 30 seconds. Alternate base and candidate for three paired 60-second runs, stopped and playing separately. Repeat the same move, stretch or relevant interaction throughout.
2. Capture UI frame intervals using the same external trace or identical temporary UI instrumentation on both builds. The existing Aurora-specific UiProbe is insufficient for general editor timing. Record p50, p95, p99, managed allocations, dropout-counter delta and any audible interruption. Never instrument the audio callback.
3. Compare paired p95 intervals. A slowdown above 10% in at least two pairs triggers investigation. Investigate any new dropout, repeated p99 spike or visible regression even below the threshold. Reproduce under controlled load, record the reason and rerun after mitigation. Do not accept an unexplained sustained slowdown or attributable dropout. This is a review protocol, not a shared-runner timing gate.

### Mandatory workload matrix

| Surface | Repeat in matched runs | Evidence |
|---|---|---|
| Arrangement and Piano Roll | Drag linked clips and stretch notes across owners, commit and cancel | Frame distribution, allocations, dropouts and Undo |
| Transport | Follow playback, record preview, switch focus and suspend for export | Frame distribution, poll counts and zero polling or autosave while suspended |
| Mixer | Show, detach, hide and restore the same metered tracks | Frame distribution and no duplicate active-meter subscriptions |
| Modular | Alternate local and global routing with scopes shown and hidden | Frame distribution, visibility-gated polling and dropout counts |
| Other hot paths | Repeat the affected waveform, meter, scope, input or redraw gesture | Same paired measurements and lifecycle counters as applicable |

Store SHA pair, machine and project configuration, per-run metrics, observed differences and disposition in the package evidence. Keep raw traces outside Git. Repeat on the integrated build before closure.

## Completion

For every PR attach local evidence and run convergence on the active child. After the last delivery package lands and temporary debt is cleared, run the following on the closeout candidate.

~~~sh
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check --final
~~~

Apply the [CI contract](contracts/ci.md). Confirm the full inventory reconciles with tracked files, no temporary baseline remains, all exceptions are valid and all required suites pass. Check architecture and agent guidance against policy, then run Spec Kit convergence before submission.
