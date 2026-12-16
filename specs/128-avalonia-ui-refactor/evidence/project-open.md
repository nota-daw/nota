# 015 · Project open and save

[Spec](../slices/015-project-open/spec.md) · [Tasks](../slices/015-project-open/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on d08ddab9

The main window opens and saves projects:

- `MainWindow.Files.cs`: `DoNewAsync`, `DoOpenAsync`, `OpenProjectAsync`, `DoSaveAsync` and `PickProjectPathAsync`.
- `MainWindow.History.cs`: `ConfirmLeaveChangesAsync`.
- `IProjectStore`: the bundle itself.

A project is clean when its fingerprint matches the one taken at the last New, Open or Save. "Save your changes?" (`SaveChangesWindow`) saves a named project in place and closes with Cancel if that save fails.

Two decisions sat inline next to the save panel and the dialog: whether Save asks where to put the project, and whether New, Open or quitting goes on after the prompt.

The [headless check](../../../tests/Nota.ModularUiTest/ProjectOpenChecks.cs) (`--project-open`) was first run against this base:

| Case | Check | Base result |
|---|---|---|
| P1 | A project saved to a bundle and then edited opens back with the same tracks, clip, track name and fingerprint, and no unsaved changes | Passed |
| P2 | Dismissing the save panel keeps the unnamed project and its edits | Passed |
| P2 | A save that fails on disk keeps the project's name and edits, and the status bar says why | Passed |
| P2 | A failed Save As over another project keeps that project's history | **Failed**: the other project's version history was erased before the save began, and the save then failed. It kept its files but lost every saved version. |

The last case is a confirmed defect, so it gets its own fix commit with the regression check. That case runs once the save panel can be answered headlessly, which the refactor provides.

Tempo is left out of P1. With audio stopped, as in all headless checks, no thread applies tempo commands to the engine, and the window then follows the engine's tempo.

## Changes

- **Refactor: save decisions apart from the panel and the prompt.** `ProjectSaves` (Presentation) owns both:
  - `AsksWhere`: only Save As, or a project never saved, opens the panel.
  - `LeaveAsync`: Cancel stays and Don't Save goes. Save goes once the project is written. A cancelled or failed save stays, with the edits still unsaved.

  `SaveChoice` moves with them. The save panel becomes a dependency (`_pickProjectPath`) that `DoSaveAsync` asks only when it has to, and a host can answer in its place.
- **Fix: a failed Save As keeps the other project's history.** `DoSaveAsync` erases a replaced project's history only after this project and all its sidecars are written to the folder. A sidecar that fails to write, such as the MIDI map, leaves that history too. A successful Save As still replaces that history with this project's.
- **Kept where they are:** `OpenProjectAsync` (loading, sidecars and the warp caches), `SaveChangesWindow`, the recent-projects menu and the welcome window, missing plug-ins, and `LinuxFileDialogs`.

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · opening a saved copy round-trips its contents | P1 headless case | The opened project has the saved tracks, clip and track name, the same fingerprint, and no unsaved changes |
| 2 · a cancel or failed save keeps the dirty project | P2 headless cases; `P2_SaveAsksWhereOnlyForSaveAsOrANewProject`, `P2_CancelStaysWithoutSaving`, `P2_DontSaveLeavesWithoutSaving`, `P2_ANamedProjectSavedByThePromptLeavesWithoutSavingAgain`, `P2_AnUnnamedProjectLeavesOnlyOnceSaved` | Each of these keeps the project's name and its unsaved edits: a dismissed panel, a failed save, and a failed Save As over another project. That last one also keeps the other project's history. A successful Save As over a project replaces its history with this one's. Cancel and a failed save at the prompt don't leave the project. |

## SC-002 · Ownership

| Path · scope | Owner · case | Decision |
|---|---|---|
| `MainWindow.Files.cs` · `MainWindow` | `ProjectSaves` · `P2_SaveAsksWhereOnlyForSaveAsOrANewProject`, P1, P2 | Extracted: asks `ProjectSaves` whether to open the panel; keeps the open and save sequence |
| `SaveChangesWindow.cs` · `SaveChangesWindow` | `SaveChangesWindow` · `P2_ANamedProjectSavedByThePromptLeavesWithoutSavingAgain` | Retained: saves a named project in place and reports Cancel on failure |
| `SaveChangesWindow.cs` · `SaveChoice` | `SaveChoice` · `P2_CancelStaysWithoutSaving` | Moved to `Nota.Presentation/Shell/ProjectSaves.cs` |
| `Nota.Presentation/Shell/ProjectSaves.cs` · `ProjectSaves`, `SaveChoice` | `ProjectSaves` · `P2_AnUnnamedProjectLeavesOnlyOnceSaved` | Added |
| `LinuxFileDialogs`, `MainWindow.MissingPlugins.cs`, `MainWindow.Recent.cs`, `MainWindow.RecentMenu.cs`, `MainWindow.Welcome.cs`, `WelcomeWindow` (4 scopes) | Their own types | Retained: file panels, recent projects and the welcome screen, with no save or dirty-state decision |

- **xUnit:** 5 tests (8 cases) in `ProjectOpenTests`.
- **Headless:** `--project-open` runs 6 checks and is added to all three platform build scripts.
- **Architecture:** no ceiling grows. The main window's size ceiling drops from 8752 to 8750. The `projects.tsv` rows for all 8 seed paths are reviewed, plus two added scopes.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~ProjectOpenTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --project-open`
