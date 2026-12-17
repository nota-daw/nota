# 012 · Window bindings

[Spec](../slices/012-bindings/spec.md) · [Tasks](../slices/012-bindings/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on 088058ef

`MainWindow.OnDataContextChanged` binds the window once, guarded by `_vm`, and its init calls (`InitControllerUi`, the scripting hub) do the same. They attach the window to three kinds of source:

- **Services that outlive the window:** the controller service, the control applier, MIDI learn, settings, MCP's arrangement refresh and project versions bridge. They come from `App.Services` as singletons. The window subscribes to their events and fills their callback slots, such as `SelectTrack`, `RunCommand` and `BeatsPerBar`.
- **Static events:** track arming, input and output setups, clip panel and tool preferences, piano roll audition and note colour, and the theme service. Some of these were attached with a `-=` before each `+=` so that a second window would not double them.
- **The window's own view model and transport:** the tick, recording tick, autosave, history and property events. The window's `Closed` handler disposes the view model.

Diagnostics are apart: `UiProbe` is an opt-in static timing probe with no subscriptions.

The [headless check](../../../tests/Nota.ModularUiTest/WindowBindingChecks.cs) ran against this base first. It runs at the end of `--detail-selection`, on the main window that has just run D1–D6. It counts the window's handlers on each source by reflection: every singleton the service container has built (two levels of fields deep), every static delegate in the App, Presentation and Application assemblies, and every object a static field holds. The compiler's cache of non-capturing lambdas is not a subscription and is skipped. A handler counts as the window's when its method belongs to `MainWindow` or to a closure `MainWindow` declared.

| Case | Check | Base result |
|---|---|---|
| B1 | The bound window listens to outside sources (55 handlers on 51 sources) and to its view model (13 on 8) | Passed |
| B1 | Setting the same view model again adds no handler anywhere | Passed |
| B2 | Closing leaves no handler of the window on an outside source | **Failed.** All but the download and update indicators, which had their own `Closed` handler, stayed |
| B2 | Closing disposes the view model: its own settings listener is gone | Passed |

In the app this has no visible effect. The process ends with its one main window, and a language restart starts a new process. Every in-process window, as the headless runners create, left its handlers behind and stayed reachable from singletons that kept calling it. The acceptance case asks for the release, so it is a fix with its own commit.

## Fix

`Shell/WindowBindings` now records each outside handler and callback slot through a [BindingSet](../../../src/managed/Nota.Presentation/Shell/BindingSet.cs). `BindingSet` subscribes a handler and keeps its removal. For a callback slot, it sets the slot and later clears it only while the slot still holds the window's value; `BeatsPerBar` falls back to its original default. The window's `Closed` handler releases the set once, newest first, then disposes the view model. That is the one disposal path. The `-=` guards before `+=` are gone, because a window now takes back what it added. The download and update indicators' own `Closed` handlers moved into the same set, so closing has one path. Slots in the integration adapters (the remote hub's host, the scripting track names and time signature) are set and cleared without being read, because reading them would add an adapter dependency the baseline refuses.

One subscription stays: the user tool registry's `Changed` in `MainWindow.Scripts.cs`. Releasing it needs a second reference to a `Nota.Scripting` event, and DEP ceilings take no exceptions. [053-external](../slices/053-external/plan.md) owns subscriptions to the integration adapters and their shutdown, so B2 names it as the single deferred handler and fails if it disappears or anything else stays. The headless B2 case and [BindingsTests](../../../tests/Nota.UnitTests/Areas/BindingsTests.cs) are the regression tests.

The view model and its transport keep their handlers. The window owns them, and closing disposes them, as before. `MainWindowViewModel.Dispose` stays the view model's single release of its own subscriptions.

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · activation twice | B1 headless cases; `B1_OneBindingGivesOneResponsePerEvent` | Binding again adds no handler; each source holds the window's handler once, so each event gets one response. |
| 2 · closing releases, D1–D6 | B2 headless cases (all 55 handlers but the one deferred to 053); `B2_DisposeReleasesEveryHandlerOnce`, `B2_DisposeLeavesOtherListenersAlone`, `B2_ReleasesRunNewestFirst`, `B2_ACallbackSlotIsClearedOnlyWhileItHoldsOurs`, `B2_ASlotCanFallBackToADefault`, `B2_NothingBindsAfterDispose` | Closing leaves none of them and disposes the view model. D1–D6 pass before the close, after the binding change. |

## SC-002 · Ownership

| Path | Decision | Owner and case | Disposition |
|---|---|---|---|
| `MainWindow.axaml.cs` · `OnDataContextChanged` | Bind once, through `WindowBindings` for outside sources | `MainWindow.Listen`/`Provide` · B1 | Retained. The handlers reach view members, so they stay where the views are built; only their lifetime moved. |
| `MainWindow.axaml.cs` · `MainWindow` | Release on close, before the view model | `BindingSet` · B2 | Retained, one disposal path. |
| `MainWindowViewModel.cs` · `Dispose` | The view model releases its own timers and listener | `MainWindowViewModel.Dispose` · B2 | Retained. |
| `Diagnostics/UiProbe.cs` | Timing probe | `UiProbe` | Retained and separate; no subscriptions. |
| `MainWindow.axaml` | Markup | `MainWindow` | Retained; no bindings to outside sources. |

Other seed scopes in these files (`AddTrack`, `MainView`, `SetView`, `RequestTempoRefresh`, the view model's settings, tick and render methods) make no binding decision and are marked retained.

- **D1–D6 after the binding change:** all 13 detail checks pass in the same run, right before B1–B2. The upper pane targets are Devices, Clip and Pattern (D1–D3, D6), the lower pane targets are the multi-clip editor and the floating panes (D4, D5). The 011 host checks H1–H2 pass as well: 43 checks in total.
- **xUnit:** 7 cases in `BindingsTests`.
- **Headless runner:** `--detail-selection` gains 4 checks; it already runs in all three platform scripts.
- **Architecture:** no DEP key grows; `MainWindow` drops from 8,761 to 8,758 lines. The `shell.tsv` rows for all four seed paths are reviewed, and nine rows name `BindingSet` and `WindowBindings`.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~BindingsTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --detail-selection`
