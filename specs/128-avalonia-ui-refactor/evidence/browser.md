# 006 · Similar sample search

[Spec](../slices/006-search/spec.md) · [Tasks](../slices/006-search/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Reproduction on 316e8df33766c1a6d08b9867b26af3cd3dc36557

Inject ControlledSampleIndex through the existing BrowserViewModel constructor. Start A, await its start signal, perform the second action, then release A. Use a temporary folder with a source WAV entry. Each synchronous index call has its own bounded release signal. The original implementation failed 9 of 13 controlled cases.

| Case | Second action and completion | Observed on develop | Expected |
|---|---|---|---|
| B1 | Complete B with a hit, then finish A with a hit, no hits or an exception | A replaces B or propagates IOException | Keep B's rows, reference and status |
| B2 | Clear the first pending search directly or clear a visible anchor while its replacement runs | A restores similar mode in both cases | Keep folder rows |
| B3 | Complete current A with no hits | Empty rows, anchor A and count zero | Preserve the localized empty feedback |
| B4 | Apply a replacement tree or reveal an existing sample, then complete A or throw | A replaces the context or leaks the exception | Preserve the applied context |
| B4 controls | Reveal a missing sample or finish a folder listing | A publishes normally | Keep the pending generation |
| Current failure | Throw IOException from Similar | The model propagates the exception to an async void handler | Prevent the exception escaping the UI and preserve the last committed list |

ShowSimilarAsync unconditionally applied the worker's hits. ClearSimilar returned before resetting anything without an anchor. ApplySampleTree and RevealSample cleared only the existing rows. BrowserView.ShowSimilar wrote the pending label before awaiting a count, then refreshed chips and status for every completion. The dispatcher exception handler in App handles a specific layout error only. No browser disposal hook existed. The original active failure test passed by asserting the exception. The correction uses the existing analysis-failure message.

## SC-001 · Controlled outcomes

Runtime at `cd29b1354`, headless fixture at `1eca95e49`. The stale completion fix and regression tests landed in `7f79f4b9c`. The active error was verified separately by replacing the exception assertion with a preservation check. It failed with IOException before `e040f6a54`. Both corrections precede the extraction.

| Acceptance | [xUnit cases](../../../tests/Nota.UnitTests/Browser/SimilarSearchTests.cs) | Result after correction |
|---|---|---|
| 1 · B1 | B1_LatestSearchOwnsRowsAndFeedback, B1_RepeatedPathHasDistinctRequests | B wins, one collection reset. An older error for the same path also leaves the current pending label intact. |
| 2 · B2 | B2_ClearRestoresFoldersEvenWithoutAnAnchor | Both direct first clear and replacement clear restore the original rows. Only the latter has a visible chip. |
| 3 · B3 | B3_CurrentEmptyKeepsTheAnchor | An empty list retains its reference and shows the existing feedback. |
| 4 · B4 | B4_AppliedTreeOrSuccessfulRevealWins, B4_UnrelatedListingOrFailedRevealLeavesSearchActive | Applied tree and successful reveal survive hits and errors. Failed reveal and independent listing allow A to finish. |
| 5 · lifecycle | DisposalSuppressesPublication, CurrentFailureKeepsCommittedRowsAndReportsAnalysisFailure | Disposed requests publish neither rows nor status. Active failure keeps the prior anchor and list, reporting failure once. |

The [headless fixture](../../../tests/Nota.ModularUiTest/SimilarSearchChecks.cs) runs a real BrowserView on the Avalonia dispatcher. It controls index completions through the model and clicks the mounted chip with a headless pointer. It checks localized pending, hit, empty and error labels, clear, rebuild, reveal, disposal and UI-thread notifications. This covers application controls without relying on the speed of an actual scan. Native window-manager behavior and physical pointer interaction were not measured.

## SC-002 · Ownership and migration

[SimilarSearchState](../../../src/managed/Nota.Presentation/Browser/SimilarSearchState.cs) owns the generation, pending request and committed anchor, rows and feedback. Only the synchronous index query goes to a worker. Clear, disposal, a newly applied tree and a successful reveal invalidate the old generation. BrowserViewModel retains folder browsing and its separate cancellation source. MainWindowViewModel forwards disposal on window close. BrowserView reads status from current state and receives the same batch reset as the list. See the [inventory](../../../tests/Nota.ArchitectureTests/Inventory/browser.tsv).

- Retain SmokeTest `--smart-samples`. The real index checks kick ranking and exclusion of loops. These are different from controlled publication order.
- Retain SmokeTest `--browser-files` for file-system navigation, sample folders, clip sources and project summaries, and `--browser` for device categories. No old assertions duplicate B1–B4.
- Add 16 xUnit cases for the missing model coverage and 11 checks in a separate ModularUiTest feature file. All three desktop scripts run `--similar-search` after `--detail-selection`. The shared fixture has no production dependency on a test project.

Reproduce with `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~SimilarSearchTests` and `dotnet run --project tests/Nota.ModularUiTest -c Release -- --similar-search`.

## Verification

- `1eca95e49509fb7d958120f80f380ea39651628f` on macOS arm64. `NOTA_DATA_DIR=$(mktemp -d) NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh` passed with 60 native tests, scanner, 70 xUnit cases, 66 architecture self-tests, 21 Detail checks, 11 similar-search checks, full smoke and scan checks.
- Strict comparison against `316e8df33` passed for 1,901 keys with no exceptions. BrowserView went from 1,698 to 1,694 and BrowserViewModel from 1,068 to 1,044. Both ceilings were lowered.
- Focused SmokeTest runs on base and candidate passed. The ordered PASS labels matched except for the generated project save time in browser-files. The candidate also passed localization, arrangement-clip-copy, piano-roll-follow, piano-roll-recording-drags, piano-roll-viewport and controller-redraw.
- No new dependency, layout, shortcut, capability, project format, engine or audio-thread change. Existing strings and controls are reused. The user-visible correction is in CHANGELOG.md.
- Converged for 006 at `1eca95e49`. Reviewed the two requirements, five scenarios, two success criteria and nine tasks against the plan and constitution. No outstanding items.
