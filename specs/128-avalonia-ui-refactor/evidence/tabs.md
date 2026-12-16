# 008 · Device tabs

[Spec](../slices/008-tabs/spec.md) · [Tasks](../slices/008-tabs/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on c3333bbed85353ae3c558a8bf69a4ef4e1e9b59d

Ceiling and Auto Filter each declared the same local `TabFrame` at the end of their `Build` method. The two copies matched character for character. The architecture baseline recorded 27 COPY windows in each body for this code. Auto Shift's similar bar shared 10 of them. Each frame kept its selection in a local `int sel = 0` and redrew the bar from it. A pointer press on a tab set `sel`, painted the bar, put the page in the host and then called the device. The device callback set `centreTab`, showed the matching right panel and refreshed the read-outs. A press on the open tab ran the same sequence again. Both devices pass `centered: false`, so the centred variant was never used. Highlight colours come from `DeviceCardKit` (`Card2`, `Brass`, `TextTertiary`, `BorderDef`) and follow the live theme. Refresh registration stays in each body through `DeviceCardContext.AddDeviceRefresher`, outside the frame. Tab labels are fixed English words in both versions.

The [headless check](../../../tests/Nota.ModularUiTest/DeviceTabsChecks.cs) ran against this base first. It puts both cards at size L on one track in one window, in each of the four built-in themes. For each card it clicks the tab sequence 1, 2, 2, 0, 1, 0 with real pointer presses and runs the device refreshers after each press. It passed all 68 checks, so the base had no defect to fix and the slice is an extraction only.

| Case | Check | Base result |
|---|---|---|
| T1 | Opens on the first page | Level and Filter in every theme |
| T1 | After each press exactly one tab has the accent underline, card fill and semibold label. The rest have none | Passed for both cards in every theme |
| T1 | Pressing a tab of one card leaves the other card's highlight as it was | Passed |
| T1 | Revisiting a page shows the same cached body and panel. Each page has its own body and panel | Passed |
| T2 | Every parameter of both devices, one moved off its default, is unchanged after browsing. `EditHistory.CanUndo` stays false after a clear | Passed in every theme |

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · T1 | [DeviceTabsTests](../../../tests/Nota.UnitTests/Devices/DeviceTabsTests.cs): T1_OpensOnTheFirstPageUnlessGivenAnother, T1_RefusesAPageItDoesNotHave (2), T1_EachPickRaisesOnceAfterTheSelectionMoved, T1_PickingTheOpenPageShowsItAgain, T1_SubscribersRunInTheOrderTheyJoined, T1_TwoCardsKeepTheirOwnPage; headless T1 | Selection moves before listeners run. The frame paints and swaps the page before the device callback. Each card keeps its own page. A press on the open page shows it again, as before. |
| 2 · T2 | Headless T2 in four themes | No parameter change, nothing to undo |

T001 also lists highlight and unchanged parameters. `DeviceTabs` has no drawing and no engine access, so those two assertions live in the headless check (T1 highlight, T2 parameters and undo) rather than in the unit file.

Captures: the headless check saved 24 frames on the base and the candidate (four themes × two cards × three pages, both cards in each frame). All 24 pairs are identical pixel for pixel.

## SC-002 · Ownership

[DeviceTabs](../../../src/managed/Nota.Presentation/Devices/DeviceTabs.cs) owns one card's page: the tab names, the selected index and one change notification per pick. It rejects an index the card does not have. [DeviceTabFrame](../../../src/managed/Nota.App/DeviceCards/DeviceTabFrame.cs) draws the bar, the read-outs and the page host with the same tokens and sizes, and calls the device after it has swapped the page. Page factories, the right panel, `centreTab` and refresh registration stay in each device body. The frame subscribes only to its own model and buttons, so a destroyed card takes its handlers with it. The unused centred layout was left out. Consort, Grain, Pentad, Auto Shift and Beat Repeat keep their own tab code, as the plan requires.

- No legacy runner covered device tabs. SmokeTest uses Ceiling and Auto Filter for DSP, true peak and automation rendering only. Those cases are untouched and are not duplicated here.
- Added seven xUnit cases (six methods, one theory with two rows) and 68 headless checks (`--device-tabs`, optional capture directory). All three platform scripts run it after `--appearance`.
- The architecture baseline drops 64 COPY windows: 27 in each body and the 10 Auto Shift shared with them, which now have no second occurrence. Auto Filter goes from 601 to 562 lines and its `Build` flow score from 135 to 126. Ceiling goes from 521 lines to under the 500-line trigger, so its SIZE entry is gone. Its `Build` flow score drops from 117 to 108. See the [inventory](../../../tests/Nota.ArchitectureTests/Inventory/devices.tsv).

Reproduce with `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~DeviceTabsTests` and `dotnet run --project tests/Nota.ModularUiTest -c Release -- --device-tabs [capture-dir]`.

## Verification

- `7aedace5d` on Windows x64. `scripts/build-win.ps1` passed the native build, scanner self-test, 85 xUnit cases, the architecture self-tests and the strict check (1,832 keys, no exceptions), the Detail, similar-search and Appearance suites and all 68 device-tab checks. In two full smoke runs the only failure was the render pool overload guard `overloaded: at most 5 late blocks within 50 ms (<= 4 …)`. It times native rendering against the wall clock and failed the same way on this machine for slice 007, whose CI passed on all three platforms. This slice changes no native or render code. The piano roll checks and the three scan checks passed. CI covers macOS and Linux.
- No new dependency, string, layout, shortcut, saved data, engine or audio-thread change. No CHANGELOG entry: nothing visible changed. The unchanged captures show this.
- Converged for 008 after convergence task T009.
