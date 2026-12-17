# 016 · Version restore and crash recovery

[Spec](../slices/016-recovery/spec.md) · [Tasks](../slices/016-recovery/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on 2259ff8a

**Version restore.** The History tab (`HistoryView`) offers Switch on a version: the button, the menu, a double-click and Enter. The tab asks the main window through `IHistoryHost`. `SwitchToVersionAsync` (`MainWindow.History.cs`) then does three things:

- offers to save unsaved changes;
- checks the version out with `IProjectHistory.Checkout`;
- reopens the bundle.

The MCP version tools call the same method without the prompt.

Whether a version can be switched to was worked out in the view, in four places. The button and the menu checked "not current and openable" in full. The double-click and Enter checked "not current" only.

**Crash recovery.** A session that didn't end cleanly leaves a snapshot (`IRecoveryStore`).

- If the welcome launcher is on, it carries the offer as a banner.
- If the launcher is off, a Recover / Discard dialog (`OfferRecoveryDialogAsync`) asks instead.

Recover loads the snapshot and points the next Save at the real bundle. Discard clears the snapshot.

The [headless check](../../../tests/Nota.ModularUiTest/RecoveryChecks.cs) (`--recovery`) was first run against this base:

| Case | Check | Base result |
|---|---|---|
| R1 | With two saved versions, asking for the first one twice in a row (a quick second click on Switch) puts the project on that version with its contents. It loads once, and exactly one request goes through | **Failed**: both requests checked the version out and both loaded the project, so the project loaded twice. With no unsaved changes Switch doesn't prompt, so nothing stops the second click. |
| R2 | Offering a crash snapshot and choosing Discard leaves the open project's contents and path as they were, with nothing loaded | Passed |

R1 is a confirmed defect, so it gets its own fix commit with the regression check.

## Changes

- **Refactor: version and recovery decisions apart from their views.**
  - `HistoryRow.CanSwitch` (Presentation) owns "not the current version, and one this build can open". The Switch button, the menu, a double-click and Enter all ask it.
  - `Recoveries.AtLaunch` decides where a launch offers a snapshot: in the launcher, in its own dialog, or nowhere.
- **Fix: one version switch at a time.** `SwitchToVersionAsync` takes a pass from `OneAtATime` (Presentation). A request that arrives while a switch runs is turned away instead of checking out and loading the project a second time. This covers the History tab and the MCP version tools.
- **Kept where they are:**
  - drawing the history graph (`HistoryGraph`, `HistoryView.LaneCell`);
  - version summaries (`VersionSummary`);
  - the `IHistoryHost` seam;
  - applying a snapshot (`ApplyPendingRecoveryAsync`).

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · Restore selects the requested version once | R1 headless case. Unit tests: `R1_AnOlderVersionThisBuildOpensCanBeSwitchedTo`, `R1_TheCurrentVersionIsNotSwitchedToAgain`, `R1_AVersionSavedByANewerNotaIsNotSwitchedTo`, `R1_ASecondRunWhileOneHoldsThePassIsTurnedAway`, `R1_TheNextRunGoesThroughOnceTheFirstEnds` | The project is on the requested version with its contents. It loads once, and the second request is turned away. Only an older version this build can open is offered. |
| 2 · Dismissing recovery leaves the current project unchanged | R2 headless case. Unit test: `R2_ALaunchOffersRecoveryInTheLauncherOrElseItsOwnDialog` | Discard keeps the open project's contents and path, with no load. The launcher carries the offer, and with the launcher off the dialog does. |

## SC-002 · Ownership

| Path · scope | Owner · case | Decision |
|---|---|---|
| `HistoryView.cs` · `HistoryView` | `HistoryRow` · `R1_TheCurrentVersionIsNotSwitchedToAgain` | Extracted: asks `HistoryRow.CanSwitch` everywhere it offers Switch |
| `HistoryView.cs` · `IHistoryHost` | `IHistoryHost` · R1 | Retained: the seam the tab switches through |
| `HistoryView.cs` · `HistoryView.LaneCell`, `HistoryGraph.cs` · `HistoryGraph`, `VersionSummary.cs` · `VersionSummary` | Their own types | Retained: drawing and describing versions, with no switch decision |
| `HistoryGraph.cs` · `HistoryRow` | `HistoryRow` · `R1_AnOlderVersionThisBuildOpensCanBeSwitchedTo` | Retained, now owns `CanSwitch` |
| `MainWindow.History.cs` · `MainWindow` | `OneAtATime` · R1 | Extracted: one switch at a time through `OneAtATime` |
| `MainWindow.Recovery.cs` · `MainWindow` | `Recoveries` · `R2_ALaunchOffersRecoveryInTheLauncherOrElseItsOwnDialog` | Extracted: asks `Recoveries.AtLaunch` where to offer a snapshot |
| `Nota.Presentation/Shell/Recoveries.cs` · `Recoveries`, `RecoveryOffer`; `Nota.Presentation/Shell/OneAtATime.cs` · `OneAtATime` | The same · R1, R2 | Added |

- **xUnit:** 7 tests (10 cases) in `RecoveryTests`.
- **Headless:** `--recovery` runs 2 checks and is added to all three platform build scripts.
- **Architecture:** no ceiling grows. The main window's size ceiling drops from 8750 to 8748. The `projects.tsv` rows for all 5 seed paths are reviewed, plus three added scopes.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~RecoveryTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --recovery`
