# 009 · Group move

[Spec](../slices/009-group-move/spec.md) · [Tasks](../slices/009-group-move/tasks.md) · [Timing](group-move-timing.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on cfd32a54

`ArrangementView.LaneControl` snapshots every selected clip with the row it starts on when a move or copy drag begins (`BeginGroupMove`). Clips a group Link added are marked as partners. Each pointer move calls `ClampRowDelta`, which returns the requested row shift or 0:

- on a move a partner is skipped;
- a destination row past either end refuses the shift;
- on a copy a group row refuses it;
- a destination of the other kind (instrument against audio) refuses it.

The move preview, the copy preview and the copy drop all use the shift it returned. The move drop reads `_moveRowDelta` from the last pointer move and turns each captured row plus the shift into a track id from the live rows. Esc and window deactivation call `CancelGesture`, which edits nothing and reloads the lanes. `PointerCaptureLost` deliberately does not cancel, because macOS raises it before `PointerReleased` on a normal release.

The new group-move cases in the [headless check](../../../tests/Nota.ModularUiTest/ArrangementClipCopyChecks.cs) ran against this base first. They drive the real lanes with pointer presses. Two of them failed, and each became its own fix commit with that case as its regression test.

| Case | Check | Base result |
|---|---|---|
| G1 | A two-clip group that would put a MIDI clip on an audio row: preview and drop keep both tracks, nothing to undo | Passed |
| G1 | A legal three-row shift: preview shift 3, both clips land three rows down, two beats later, one undo returns them | Passed |
| G1 | A member that would land on the group row under the last instrument track: preview shift 0, the group keeps its tracks and keeps its horizontal move | Passed |
| G1 | Two audio clips on the last two rows moved down one, so the lower one has no row: preview shift 0, both keep their tracks and take the horizontal move | Passed |
| G1 | An audio clip dragged onto a group row | **Failed.** The preview drew it on the group row (shift −5). The engine refused the drop and the clip went back to its track |
| G2 | A linked partner on a move keeps its track. An audio row two below it does not stop the shift | Passed |
| G2 | A copy checks the partner's destination: its audio row refuses the whole copy | Passed |
| G2 | A copy of an audio clip onto a group row is refused | Passed |
| AC3 | Focus loss (the `Deactivated` path) during a group move, then release: nothing moves, nothing to undo | Passed |
| AC3 | A track above a dragged group is removed during the drag, then release | **Failed.** The clips landed one track lower than the preview showed |

## Fixes

1. **Rows that hold no clips.** Group rows now refuse dragged clips on move and on copy. The keyboard ⌥↑/⌥↓ moves already used this rule (`TakesClipsFrom`), which also names return rows. The policy keeps both. Return tracks are drawn in the footer lanes, not as lane rows, so a lane drag never reaches one; the return part is covered only in xUnit. The headless group-row G1 case and `G1_NoClipLandsOnARowThatHoldsNone` are the regression tests.
2. **Rows that change under the drag.** The policy keeps the track id of every row from when the drag started. If the live rows differ on the next pointer move or on release, the drag is cancelled and the lanes reload before anything is edited. The headless row-change case and `G2_ARowChangeUnderTheDragIsSeen` (removed, added and reordered rows) are the regression tests.

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · G1 | [GroupMoveTests](../../../tests/Nota.UnitTests/Arrangement/GroupMoveTests.cs): G1_LegalShiftIsKeptWhole (3 rows), G1_OneInvalidDestinationZeroesTheWholeShift (4), G1_MixedKindsNeedMatchingRowsForEveryClip, G1_ZeroRequestIsZeroEvenWithoutMembers, G1_TheShiftDoesNotDependOnHowOftenItIsAsked, G1_NoClipLandsOnARowThatHoldsNone (2), G1_RefusesAMemberOutsideItsRows; headless G1 | An invalid required destination zeroes the whole vertical shift. A valid shift lands where the preview drew it. Horizontal movement is unchanged. |
| 2 · G2 | G2_PartnerKeepsItsTrackOnMoveAndDoesNotLimitTheShift, G2_CopyChecksThePartnersDestination, G2_CopyRefusesAGroupRow, G2_ThePolicyKeepsTheRowsItStartedWith, G2_ARowChangeUnderTheDragIsSeen, G2_EachClipLandsOnTheTrackThePreviewDrew; headless G2 | Partners do not limit a move and keep their tracks. A copy checks every destination, partners included, and refuses group rows. |
| 3 · release, focus, timing | Headless focus loss and row change; [timing](group-move-timing.md) in three matched pairs, stopped and playing | Focus loss cancels without an edit. The release path still commits on `PointerReleased` and does not cancel on `PointerCaptureLost`; the comment and code that keep macOS releases committing are unchanged. No timing pair crossed the review threshold, and no run had a dropout. |

The macOS release order (capture lost before release) cannot be reproduced on Windows or in the headless platform. The handler that decides it, `OnPointerReleased`, keeps its first branches and gains only the row-change call. `--arrangement-clip-copy` was not in any platform script before this slice. It now runs in all three, so the macOS and Linux CI runners execute these checks too.

## SC-002 · Ownership

[GroupMovePolicy](../../../src/managed/Nota.Presentation/Arrangement/GroupMovePolicy.cs) owns the vertical shift. It takes the rows and dragged clips when the drag starts, with no Avalonia or engine types. It answers three questions:

- `Shift`: how many rows the whole group moves;
- `TrackFor`: which track each clip lands on;
- `Matches`: whether the shown rows are still the ones the drag started with.

The move preview, the copy preview and both drops ask the same instance. The lane keeps pointer capture, autoscroll, snapping, the sample-load and new-track drops, drawing and cancellation. The engine still validates the final block move or copy.

- **Smoke test:** the four pure ⌥↑/⌥↓ `RowShift` cases moved unchanged from `tests/Nota.SmokeTest/ArrangementMovesTests.cs` to xUnit. The nudge, header range, engine reindexing, undo and new-track cases stay in the smoke test (`--moves` and the full run).
- **Headless runner:** `--arrangement-clip-copy` moved out of `Program.cs` unchanged into `ArrangementClipCopyChecks.cs`. The switch, its 39 existing checks and its exit status are the same: 39 of 39 on the base and after the move. It now has 53 checks, adding 14 for group moves.
- **xUnit:** 23 cases in `GroupMoveTests`: 19 for the policy and 4 migrated row-shift cases.
- **Detail (T006):** after the fixes, `--detail-selection` passes all 26 checks, D1–D6 included. An edit after selection changes still reaches the clip it was meant for.
- **Architecture:** `ArrangementView.LaneControl` drops from 2,287 to 2,279 lines and `OnPointerReleased`'s flow score from 75 to 71. `ClampRowDelta`'s inventory row points at `GroupMovePolicy`.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~GroupMoveTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --arrangement-clip-copy`

## Verification

- `1a664fc46` on Windows x64. `scripts/build-win.ps1` passed the native build, scanner self-test, 108 xUnit cases, the architecture self-tests and the strict check (1,832 keys, no exceptions), and the Detail (26 of 26), similar-search, Appearance and device-tab suites. The first full smoke run failed one wall-clock guard, `scripting: 20 beat listeners … slowest tick 4.02 ms`. A rerun failed a different render-cost timing guard (worst block 8.9 ms against a 5.3 ms buffer). The third run passed all 8,622 checks. Neither guard touches the Arrangement lanes. After smoke, `--arrangement-clip-copy` (53 of 53), the piano roll checks and the three scan checks passed. CI covers macOS and Linux.
- One user-visible fix, recorded in CHANGELOG under Fixed. No new dependency, string, layout, shortcut, saved data, engine, ABI or audio-thread change. New sources carry the two-line SPDX header. The user guide describes neither of the fixed cases, so it needs no update.
- Converged for 009 after convergence task T009.
