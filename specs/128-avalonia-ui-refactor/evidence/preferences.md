# 007 · Appearance preferences

[Spec](../slices/007-appearance/spec.md) · [Tasks](../slices/007-appearance/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on ed16f48d630af4922d90cb2a0e560fec858a7bcd

Settings → Appearance drew the track-header side (#72) and the menu bar (#518) with two copies of the same picker, `PreferencesWindow.HeaderSidePicker` and `PreferencesWindow.MenuBarPicker`. The architecture baseline listed them as two COPY findings. Each picker resolved `ISettingsService` through `App.Services`, repainted from `Settings.Changed` while attached and skipped the save when the clicked value was already stored. `MenuBarRows` left the menu selector out when `MainWindow.HasMenuKey` was false (macOS).

Five places built the window with `new PreferencesWindow(new SettingsViewModel(settings), …)`: `MainWindow.Menu`, `MainWindow.Commands`, `MainWindow.Downloads`, `MainWindow.Welcome` and `Skins/SkinPreviewRenderer`. The constructor discarded the model (`_ = vm`). `SettingsViewModel` wrote `ToolbarSide`, a choice that no view shows since the fixed toolbar layout. The theme preview in `SkinPreviewRenderer` opens the same window and reads no Appearance state.

The [headless check](../../../tests/Nota.ModularUiTest/AppearanceChecks.cs) ran first against this base with the old constructor. It passed all five cases, so the original behavior had no defect to fix and the slice is an extraction only.

| Case | Action | Base result |
|---|---|---|
| A1 header side | Open, click current, click other, close, reopen | Writes 0, 0, 1, 0, 0. Reopened pane shows the new side. |
| A1 menu bar | Same sequence | Writes 0, 0, 1, 0, 0 |
| A2 header side | Save from outside while the pane is open | One external write, selector follows |
| A2 menu bar | Same | One external write, selector follows |
| A2 macOS | `HasMenuKey` false | Menu selector absent, header selector present |

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · A1 | [AppearanceTests](../../../tests/Nota.UnitTests/Preferences/AppearanceTests.cs) A1_WritesOnlyAChangedChoice (both choices), A1_ChoiceNotifiesOnceAndFollowsTheSave; headless A1 | Writes 0, 0, 1, 0, 0. One property change per choice. |
| 2 · A2 | A2_ExternalChangeUpdatesOnceWithoutWriting (both choices), A2_RepeatedAttachKeepsOneSubscription, A2_ReattachReadsChangesMadeWhileDetached; headless A2 | One update per external change, no extra write. A second attach keeps one listener. A detached model ignores changes and re-reads them on attach. Menu selector absent without a menu key. |

## SC-002 · Ownership

[AppearanceViewModel](../../../src/managed/Nota.Presentation/Preferences/AppearanceViewModel.cs) owns both decisions: what the pane shows and whether a click saves. It takes the settings service explicitly. [AppearanceSection](../../../src/managed/Nota.App/Features/Preferences/AppearanceSection.cs) draws the two segmented selectors, attaches the model while on screen and keeps the platform capability check. `PreferencesWindow` takes `ISettingsService` in place of the ignored model. All five entry points pass the service they already resolved. `SettingsViewModel` is retired. `Settings.ToolbarSide` and its saved key stay as they are.

- No legacy runner covered these pickers. SmokeTest reads `PreferencesWindow.cs` as text only for page ids and the theme card preview, both untouched. ModularUiTest builds the window for Shortcuts captures, now with `null!` settings as before.
- Added seven xUnit cases and five headless checks (`--appearance`). All three platform scripts run it after `--similar-search`.
- `specs/071-multiple-cc-lanes/validation/Program.cs`, outside the review boundary, builds the window the same way. It is a historical probe that no build or CI job compiles. Its constructor call was updated so the probe still builds if someone runs it again.
- The architecture baseline drops both COPY findings and the two `App.Services` uses. `PreferencesWindow` goes from 5,483 to 5,385 lines. See the [inventory](../../../tests/Nota.ArchitectureTests/Inventory/preferences.tsv).

Reproduce with `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~AppearanceTests` and `dotnet run --project tests/Nota.ModularUiTest -c Release -- --appearance`.

## Verification

- `e58033d5f` on Windows x64. `scripts/build-win.ps1` passed the native build, scanner self-test, 78 xUnit cases, 66 architecture self-tests and the strict check (1,897 keys, no exceptions), 26 Detail checks, 11 similar-search checks and 5 Appearance checks. In the full smoke run the render pool overload guards (`overloaded: … blocks late`) failed on this machine. They measure wall-clock lateness of native rendering. Run alone with `--perf`, they passed twice and failed once with no source change. The remaining smoke cases, the piano roll checks and the three scan checks passed. CI covers macOS and Linux.
- Skin preview: `SkinPreviewRenderer` opens this window on Appearance for the MCP theme preview, and no test reaches it. The Appearance page was rendered headlessly at 880 × 1700 on `ed16f48d` and on the candidate with the same native build, scratch settings and Studio Dark. Two candidate captures matched the base pixel for pixel. A third differed only in the Downloads badge, which fills in after the asynchronous store load, and also differed from the other candidate captures. The capture hook was local and is not committed.
- No new dependency, string, control, layout, shortcut, saved key, engine or audio-thread change. No CHANGELOG entry: nothing visible changed.
- Converged for 007 after the convergence tasks T009–T010.
