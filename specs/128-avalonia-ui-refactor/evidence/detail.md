# 005 · Detail selection

[Acceptance](../slices/005-detail/spec.md) · [Tasks](../slices/005-detail/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## SC-001 · Host comparison

Base `757cd1c96220d446d66f7bf29f13743cb31f98e8` (#1268). Candidate `aeedebbc5f5f875c74d91b8a5047ef19dda497eb`. Replayed the same [fixture](../../../tests/Nota.ModularUiTest/DetailSelectionChecks.cs) on macOS with the real MainWindow, Avalonia Headless and engine. Only the test switch and helper were copied to the base. Each process creates isolated data, two MIDI tracks with overlapping clips, a generated WAV on an audio track and filled and empty Session slots. The comparison covers controls and engine state. It does not measure native window-manager focus or pixel appearance.

| Case | Observed on base | Decision coverage in DetailSelectionTests |
|---|---|---|
| D1 | Devices stays visible and keyboard focus stays put. Clip opens slot 0 on the first track. Committing note 64 edits only that slot. Undo empties it. | D1_DevicesPreparesSlotWithoutSwitching |
| D2 | Selecting empty slot 1 replaces Clip with a placeholder, releases the editor and disables Pattern. | D2_EmptySlotClearsEditorAndPattern |
| D3 | Pattern opens for MIDI. Selecting the audio track displays its audio editor. | D3_PatternRequiresMidi |
| D4 | The second track arms. Both MIDI clips remain selected and the same editor stays mounted. | D4_ActiveMidiSetKeepsEditor, MultiEditorNarrowsOnlyToOneMidiClip |
| D5 | Undocking transfers Clip. Selecting the other track without a clip clears the upper pane and changes the device chain. Docking restores Devices. | D5_FloatingPaneClearsAndDevicesFollow |
| D6 | Track mode opens the second track's first MIDI clip. Clearing selection clears both arrangement IDs. Following creates no undo entry. | D6_FirstMidiIsOnlyAFallback, TrackModeReconcilesAfterSplitAndFollowsNewIndex, SessionDoesNotFallBackToArrangement |

## SC-002 · Ownership and test review

[DetailDecision](../../../src/managed/Nota.Presentation/Detail/DetailDecision.cs) owns track (D3–D6), slot (D1–D3) and clip (selection narrowing and reindexing) rules. Arrangement indices and Session scenes have different types. DetailCoordinatorTests check arm order, nested notifications, exception recovery with a new target and a docking round trip. DetailHost reads current controls on each notification and applies the result. Window handlers retain rendering, focus and the lifetime of the floating window. The [registry](../../../tests/Nota.ArchitectureTests/Inventory/detail.tsv) leaves unrelated editor ownership open for 011.

| Runner and case | Disposition and reason |
|---|---|
| SmokeTest Session properties and follow actions | Retain engine transport and persistence checks in the full smoke suite. These actions do not drive MainWindow tabs. |
| ModularUiTest `--session-editor` | Retain all 8 checks including launch, duplicate, empty deletion and audio target edits. D1–D3 cover the missing tab decisions. |
| ModularUiTest `--midi-editor` | Retain all 3 checks for expression, gesture Undo and envelope persistence. D3 covers the transition away from Pattern. |
| ModularUiTest `--piano-roll-follow` | Retain all 25 playhead checks. D4–D6 cover selection and host changes. |
| Missing selection coverage | Add the xUnit cases above and `--detail-selection` in a separate feature file. The runner dispatches the switch and propagates failures. No legacy assertion was removed. |

## Verification

- All six rows matched on the candidate. Compared the ordered PASS labels and exit codes for the four ModularUiTest runs on both revisions. Session 8, MIDI 3, Detail 17 and Piano Roll follow 25 matched, with no failures.
- `dotnet test tests/Nota.UnitTests -c Release --no-build --filter FullyQualifiedName~Nota.UnitTests.Detail` discovered and passed 16 cases. The existing platform builds run the complete xUnit suite. The headless Detail switch is an additional focused run.
- `NOTA_DATA_DIR=$(mktemp -d) NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh` passed on macOS arm64 including 60 native tests, scanner, 44 xUnit cases, 66 architecture self-tests, enforcement, smoke and scan checks. Localization, arrangement-clip-copy, piano-roll-recording-drags, piano-roll-viewport and controller-redraw also passed separately.
- Enforce compared 1,901 keys against develop with no unapproved growth. MainWindow fell from 8,871 to 8,792. Lowered its 8,870 ceiling to 8,792, removed its exception and retired the old FollowTrack FLOW entry (25). The ArrangementView exception remains unchanged.
- Converged for 005 at `aeedebbc`. Reviewed both requirements, all six cases, both success criteria, ten tasks and the plan against the constitution. No new dependency, native edit, user-visible behavior, localization, saved format or documentation change required. New source headers checked. Windows and Linux verification runs in CI.

## Review follow-up · #1271

The initial D3 and D6 checks missed a direct Devices → Pattern → same-track header transition. Both Track mode variants failed on the proposed refactor. [Regression results](../../../.specify/bugs/detail-stale-pattern/test.md) compare 757cd1c9, 8fccd80ff and 0a9475b4f. All 21 host checks now match develop. The macOS, Linux and Windows build scripts run `--detail-selection` automatically before smoke.

## Integration with develop at 986413c7a

Two changes landed after the initial checks. Utility tests from #1254 used the removed engine API. Commit 386e1e58c updates only the fixture calls and preserves the seven true-peak checks (#1091). The loop resize changes from #1252 invalidated the ArrangementView exception and increased LaneControl size and release complexity. Commit cd2c0fdf2 separates the viewport, resize commit and loop rule. The 039 and 041 inventories retain their full review scope.

| Enforced measurement | Observed on develop | Previous ceiling | New ceiling |
|---|---:|---:|---:|
| ArrangementView SIZE | 6630 | 6588 | 6575 |
| LaneControl SIZE | 2329 | 2299 | 2287 |
| LaneControl.OnPointerReleased FLOW | 88 | 81 | 75 |

The combined branch removes both temporary exceptions. The 66 arrangement-clip-loop, 25 piano-roll-follow and 39 arrangement-clip-copy labels matched in order before and after the extraction. Ten LoopResizeTests cases cover aligned, offset, missing, invalid, unshortened and audio-timed loops. The host checks retain gesture, undo, geometry and redraw coverage.
