# 014 · Startup and shutdown ownership

[Spec](../slices/014-startup/spec.md) · [Tasks](../slices/014-startup/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on d0edafc0

`App.OnFrameworkInitializationCompleted` is the composition root. It builds one service container, resolves the engine lazily so the splash paints first, shows the splash, and swaps it for the main window. Feature services come from the container. The engine has one lifetime: the container's factory creates it once.

Quitting was split across six `Exit` handlers, in the order they were added:

1. Stop the Linux plugin pump, stop audio and dispose the engine.
2. Run a downloaded update's installer. When a language restart is also pending, the installer owns the relaunch.
3. Cancel running update checks and downloads.
4. Cancel Settings ▸ Downloads installs.
5. Finish pending password store writes.
6. Run a requested restart.

The main window disposed its view model as it closed. That view model disposed the Browser view model. The container was never disposed, so nothing released the other services it built.

Help ▸ Check for updates picked its dialog from the check's result and acted on the answer in the same method as the dialogs.

The [headless check](../../../tests/Nota.ModularUiTest/StartupChecks.cs) (`--startup`) was first run against this base:

| Case | Check | Base result |
|---|---|---|
| S1 | Every disposable service the app built is the container's, once | Passed: the Browser and main view models, the engine, the sample index and the scripting service |
| S1 | Quitting releases the services | **Failed**: the container was kept, the script host kept running, and the sample index left unsaved the analyses that landed after its last periodic save. Only the engine was disposed. |
| S2 | Dismissing an update leaves the window and project open (Available, Ready, Failed; from the status bar cross and from Not now) | Passed: the window stays open, nothing closes it, tracks are unchanged and no restart is requested |

The S1 release failure is a confirmed defect. Users notice it as files the sample library analyses again on the next launch, so it gets its own fix commit with the regression check.

## Changes

- **Refactor: one owner for exit.** `App.Shutdown` runs the same six steps in one place and order. It takes the container as an argument rather than reading the global.
- **Refactor: update decisions apart from their dialogs.** `UpdatePrompts.After` picks the prompt from a check's result. `UpdatePrompts.Answer` says what an answer does: only accepting restarts a downloaded update or downloads an available one. Later, or closing the dialog, does nothing. The window shows the same dialogs with the same text.
- **Fix: release every service once.** `App.Shutdown` disposes the container after the other steps and before the restart. The container releases each service it built once, newest first, so the engine goes last. Audio still stops first.
  - The window still disposes its view model as it closes, so autosave and the clock stop with it.
  - The view model's `Dispose` now runs once, which makes the container's call at exit a no-op.
  - The view model no longer disposes the Browser view model, which belongs to the container.
  - The sample index writes one save at a time, so its last save at quit waits for a save a scan thread is still writing. That save has already cleared the dirty flag, so without the wait the app could exit before its file lands.
- **Kept where they are:** the splash and its minimum time on screen, crash recovery's session marker, the graphics and language startup, `AppUpdates` (stage, schedule and download) and `AppRestart` (its relaunch helper).

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · a normal launch and close start and dispose each application service once | S1 headless cases | The container owns each of the five disposable services once. Quitting releases the container, disposes the engine, stops the script host and saves the sample index, after a save a scan thread is still writing. The view model's second `Dispose` does nothing. |
| 2 · dismissing an update leaves the current window and project open | S2 headless case; `S2_ACheckShowsOnePrompt`, `S2_LaterLeavesTheWindowAndProjectOpen`, `S2_OnlyAcceptingADownloadedUpdateRestarts` | Dismissing an available, downloaded or failed update, from the cross or Not now, leaves the window open with its tracks and asks for no restart. Later in Check for updates leads to no action for any prompt. |

## SC-002 · Ownership

| Path · scope | Owner · case | Decision |
|---|---|---|
| `App.axaml.cs` · `App` | `App` · S1 | Retained: the composition root, which builds the container and starts the windows |
| `App.axaml.cs` · `App.Shutdown` | `App.Shutdown` · S1 | Extracted from six `Exit` handlers; releases the container |
| `MainWindow.Updates.cs` · `MainWindow` | `UpdatePrompts` · `S2_LaterLeavesTheWindowAndProjectOpen` | Extracted: the window shows the dialog `UpdatePrompts` picks and does what the answer says |
| `Nota.Presentation/Shell/UpdatePrompt.cs` · `UpdatePrompts` | `UpdatePrompts` · `S2_OnlyAcceptingADownloadedUpdateRestarts` | Added |
| `AppUpdates.cs` · `AppUpdates` | `AppUpdates` · S2 | Retained: owns the update's stage, Not now and the download |
| `AppRestart.cs` · `AppRestart` | `AppRestart` · S1 | Retained: runs last in `App.Shutdown` |
| `AppUpdates.Stage`, `AppInfo`, `AboutWindow`, `App.axaml`, `Changelog.cs` (6 types), `ImeLogNoiseFilter` (2), `NotaDocs`, `Program`, `SplashWindow`, `WhatsNewWindow` (2) | Their own types | Retained: data, parsing and views with no startup or shutdown decision |

- **xUnit:** 3 tests (8 cases) in `StartupTests`.
- **Headless:** `--startup` runs 3 checks and is added to all three platform build scripts.
- **Architecture:** no ceiling grows. App start's flow ceiling drops from 25 to 21 and the main window's size ceiling from 8758 to 8752. The `shell.tsv` rows for all 13 seed paths are reviewed, plus two added scopes.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~StartupTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --startup`
