# 011 · Editor host

[Spec](../slices/011-editor-host/spec.md) · [Tasks](../slices/011-editor-host/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on 088058ef

The Devices/Clip detail panel docks under the Arrangement or floats in its own `DetailWindow` (the pop-out button). The editors are moved between hosts, never rebuilt:

- **Undock** (`MainWindow.OnToggleDetailWindow`). It creates the window and subscribes the main window's `DockRequested` and `Deactivated` handlers. It enables MIDI learn and attaches the controller menu and focus overlay to the window. It then moves the device chain to the bottom pane. The clip pane takes the docked clip editor (MIDI, audio or Pattern) when one is on screen, else the last clip editor shown, else a "select a clip" hint. Last, it hides the docked panel.
- **While floating**, `DeviceHost` and `ClipDetailHost` route new content to the window's panes. `SetHost` detaches a control from its old parent and flushes other windows' layout before it attaches the control, so no layout entry outlives the move.
- **Dock** (`DetailWindow.OnClosing` → `MainWindow.DockDetail`). The window empties both panes and flushes its layout, then raises `DockRequested`. The main window unsubscribes both handlers and forgets the window. It reopens Devices for the selected track, else for the last instrument track, and resyncs the Clip tab. The window releases its settings listener when it closes, and the focus overlay drops its controller subscriptions when it leaves the visual tree. On application shutdown the window closes without re-docking.

Choosing the editor and its clip is not part of this move. `DetailDecision` (005) decides it from the selection, and `BuildClipEditor` builds the editor for the clip it is given. The two stay separate.

The new host cases in the [headless check](../../../tests/Nota.ModularUiTest/DetailSelectionChecks.cs) ran against this base first. They drive the real `MainWindow` through the pop-out command and the window's own close, two rounds in a row, before the existing D1–D6 checks. All 13 passed, so the change carries no fix commit.

| Case | Check | Base result |
|---|---|---|
| H1 | Undock moves the same clip editor and the selected track's device chain, and hides the docked panel (×2) | Passed |
| H2 | The detached window adds one settings listener (×2) | Passed |
| H2 | Closing the window empties both panes, forgets it, shows the docked panel and re-docks on Devices (×2) | Passed |
| H2 | Closing releases the settings listener: the count returns to what it was before undocking (×2) | Passed |
| H1 | The Clip tab after docking shows the same editor instance on the same track and clip, with the same piano roll (×2) | Passed |
| H1 | An edit after docking reaches that clip, and one undo restores it | Passed |
| H2 | After the window closed, selecting another track still moves the docked Devices to it | Passed |

D1–D6 then run unchanged on the main window that has undocked and docked twice, and pass, 26 of 26.

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · docking keeps the editor and target | H1 headless cases; [EditorHostTests](../../../tests/Nota.UnitTests/Areas/EditorHostTests.cs) `H1_UndockTakesTheEditorOnScreenThenTheLastOne` (4 cases) | The editor moves as the same instance and keeps its clip. An edit after docking lands in that clip, with one undo step. |
| 2 · closing leaves services alive, D1–D6 | H2 headless cases; `H2_DockReopensDevicesForTheSelectedTrackThenTheLastInstrument` (6 cases); D1–D6 after two rounds | Closing releases the window's listener once per round and leaves the engine, settings and selection routing working. D1–D6 pass after both rounds. |

The inventory names headless cases by short IDs: `H1_DockingRetainsEditorAndClip`, `H2_ClosingReleasesSettingsListener` and `H2_ClosingRedocksOnDevices` are the H1/H2 checks with those outcomes in `--detail-selection`.

## SC-002 · Ownership

[EditorHostTransfer](../../../src/managed/Nota.Presentation/Detail/EditorHostTransfer.cs) owns the two rules of the transfer: what the detached clip pane takes (`Undock`) and which track Devices reopens on (`DockDevicesTrack`). It has no Avalonia or engine types. The main window asks it in `OnToggleDetailWindow` and `DockDetail`.

Retained in App, with the reason:

| Path | Decision | Owner and case | Why it stays |
|---|---|---|---|
| `DetailWindow.cs` | Host panes, settings listener, emptying the panes before docking | `DetailWindow` · H2 | Window lifetime and layout queues belong to the window. The listener is released on `Closed`, once, as the H2 count shows. |
| `MainWindow.DetailWindow.cs` | Handler wiring, `SetHost`, hiding and showing the docked panel | `MainWindow` · H2 | Pointer, focus and layout concerns. `DockDetail` unsubscribes and clears `_detailWindow` on its first call and does nothing once it is clear, so the handlers come off once. |
| `MainWindow.Detail.cs` · `BuildClipEditor` | Building an editor for a given clip set | `MainWindow.BuildClipEditor` · H1 | Construction is already apart from selection: `DetailDecision` picks the clip, this builds for it. |
| `MainWindow.Detail.cs` · `ShowDevices` | Showing a track's device chain in the current host | `MainWindow.ShowDevices` · H2 | Host routing through `DeviceHost`; covered by the re-dock and D5 cases. |
| `MainWindow.Detail.cs` · `MainWindow` | Following selection into the panel | `DetailDecision` · D1–D6 | Moved in 005; rechecked here after two host rounds. |

- **xUnit:** 10 cases in `EditorHostTests`.
- **Headless runner:** `--detail-selection` grows from 26 to 39 checks; it already runs in all three platform scripts.
- **Architecture:** `MainWindow` drops from 8,762 to 8,761 lines. Five seed rows in `detail.tsv` are verified, and three rows name `EditorHostTransfer`.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~EditorHostTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --detail-selection`

## Verification

- `79ddb0da` on Windows x64. `scripts/build-win.ps1` passed in one run: the native build and tests, the scanner self-test, 118 xUnit cases, the architecture self-tests and strict check (1,832 keys, none above limits), the Detail (39 of 39), similar-search, Appearance, device-tab, Arrangement clip copy and Piano Roll stretch suites, all 8,622 smoke checks, the piano roll viewport and controller redraw checks and the three scan checks. CI covers macOS and Linux.
- No user-visible change, so CHANGELOG and the user guide need no update. No new dependency, string, layout, shortcut, saved data, engine, ABI or audio-thread change. New sources carry the two-line SPDX header.
- Converged for 011 with no convergence tasks.
