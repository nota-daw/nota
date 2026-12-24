# 038 · Own refresh registrations per card

Base 7fa18370. Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK 10.0.404,
Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

At 7fa18370 Detail's cards shared four view-wide lists: device callbacks, rack parameters,
instrument knobs and one instrument graph. A context kept from a replaced card still wrote to
them. Modular's node cards, DeviceWindow and ScopeWindow each kept a list of their own.
CardRefresh now holds what one shown card registered and ends with it. CardRefreshHost owns
the shown cards, the order of a tick and their replacement.

- C1 · One refresh reaches each active card once. CardContextTests checks the phase order,
  one call per card and one callback after repeated rebuilds. CardContextChecks rebuilds the
  real chain 20 times and changes one engine parameter: one knob follows it.
- C2 · Disposed cards receive no further callbacks. CardContextTests replaces cards between
  and during ticks. CardContextChecks keeps the first cards' registrations, rebuilds and ticks:
  none runs and none can join. A refilled or closed DeviceWindow or ScopeWindow retires its
  content. A removed track clears the panel.

Factory selection and instance state. The factories return shared strategies.
CustomInstrumentCard was the one that kept state, the track of the last card built. It now
reads the track from the card's own editing access. CardContextChecks builds the cards of two
custom instruments with 3 and 5 voices and reads 1/3 and 1/5, then clears a sample slot on one
track and keeps the other's. No wrong count was reproduced in the app before the change.

Modular and Detail share one rule for an instrument knob that follows automation
(DeviceChainView.FollowInstrument). Modular keeps its own list for rows that are not cards.

Retained as they are: CardLayout, DeviceCardFactory, DeviceParamControls, the rack commands and
selection in DeviceCardContext, ParamPickerModel and the custom device editor. They hold no
refresh lifetime.

Defect found in review. A rack device's parameter window registered its rows through the card it
was opened from. At 7fa18370 a rebuild cleared those rows, so the knobs stopped following outside
edits until the window was refilled. With one owner per card the refill no longer helped either.
The window now owns its rows. CardContextChecks opens the effect and instrument windows of a rack
chain and checks them when opened, after a chain rebuild and after a refill. Both cases failed
before the fix. A card that had registered nothing is now retired as well (CardContextTests).

## Existing tests

| Case | Decision | Now |
|---|---|---|
| Picker model checks inline in Nota.ModularUiTest/Program.cs | moved | ParamPickerTests |
| EffectsChecks reading the view's private lists | kept, reads the shown cards | EffectsChecks |
| DevicePatchChecks building CustomDeviceCard directly | kept, builds through CustomDeviceBody | DevicePatchChecks |
| Sample rows of a custom instrument, no earlier case | added | CardContextChecks |

## Matched performance runs

Temporary headless capture, never committed. Detail at 2200×300 with a Synth, Compressor,
Dynamic EQ and Shutter. Each frame renders 6 blocks of 256 samples offline,
changes one parameter, ticks the cards and captures the window. Every
15 frames the panel switches to an empty track and back, 120 times in a measured run. 30 s warm-up, then 1,800 frames. Work is the time of one frame on the UI
thread. Rebuild frames exceed the 33 ms target on both revisions, so runs last longer than
60 s. No physical output was used. The candidate build predates two later edits outside this
trace: the custom instrument card and Modular's use of the shared knob rule.

| Run | Base work p50/p95/p99 ms | Candidate work p50/p95/p99 ms | p95 change | Bytes base / candidate | Xruns |
|---|---|---|---:|---|---|
| stop 1 | 67.733/111.696/132.327 | 67.913/107.080/127.724 | -4.1% | 2191488272 / 2190175392 | 0 / 0 |
| stop 2 | 66.804/109.864/128.628 | 67.834/111.409/129.076 | +1.4% | 2191475024 / 2192313480 | 0 / 0 |
| stop 3 | 67.758/112.326/131.526 | 68.198/114.082/167.760 | +1.6% | 2191775760 / 2192068232 | 0 / 0 |
| play 1 | 66.004/106.461/121.764 | 66.051/106.666/122.506 | +0.2% | 2192557160 / 2192240320 | 0 / 0 |
| play 2 | 67.336/119.064/155.641 | 66.654/114.158/133.144 | -4.1% | 2192072824 / 2192287792 | 0 / 0 |
| play 3 (disturbed) | 70.349/192.515/551.675 | 261.243/569.096/730.531 | +195.6% | 2192311296 / 2199331528 | 0 / 0 |
| play 3 (repeat) | 68.061/114.561/133.594 | 68.602/123.296/158.108 | +7.6% | 2192409520 / 2192094496 | 0 / 0 |
| stop 4 try1 (disturbed) | 69.035/117.403/159.938 | 71.115/174.154/343.756 | +48.3% | 2191555088 / 2196116264 | 0 / 0 |
| stop 4 try2 (disturbed) | 69.536/123.779/164.395 | 67.568/113.054/130.228 | -8.7% | 2193759832 / 2191798280 | 0 / 0 |
| stop 4 try3 (disturbed) | 70.659/163.962/266.069 | 136.925/492.196/627.618 | +200.2% | 2194857560 / 2196284504 | 0 / 0 |
| stop 4 try4 (disturbed) | 67.264/111.065/130.963 | 67.563/122.778/172.510 | +10.5% | 2190096632 / 2192009472 | 0 / 0 |
| stop 5 try1 (disturbed) | 68.032/128.122/265.614 | 66.369/108.116/122.743 | -15.6% | 2193741160 / 2192860480 | 0 / 0 |
| stop 5 try2 (clean) | 67.199/109.000/127.634 | 67.414/135.406/195.931 | +24.2% | 2190926400 / 2192152736 | 0 / 0 |
| play 4 try1 (clean) | 67.543/116.255/154.467 | 67.334/110.996/129.192 | -4.5% | 2193320128 / 2191875352 | 0 / 0 |
| play 5 try1 (disturbed) | 67.723/134.596/285.523 | 65.900/106.041/120.316 | -21.2% | 2192192832 / 2192195056 | 0 / 0 |
| play 5 try2 (clean) | 65.859/105.635/120.524 | 65.998/106.664/122.472 | +1.0% | 2191880912 / 2192643416 | 0 / 0 |

A native build of another checkout took every core during play 3, so that pair was repeated.
p99 rose in stop 3 and in the play 3 repeat, so two more pairs per mode followed. They recorded
whether compilers used processor time during the pair. Other load was not recorded. Stop 4 never
got a pair free of compiler work in four tries. All runs are listed.

- p95 rose by more than 10% in one of the three pairs recorded as clean, stop 5 try 2 (+24.2%).
  The other two gave -4.5% and +1.0%. The candidate's stop 5 try 1 gave 108.116 ms.
- p99 above 145 ms occurs in 8 of 16 base runs and 7 of 16 candidate runs.
- The best runs match: p95 105.635 ms against 106.041 ms, p99 120.524 ms against 120.316 ms.
- Allocated bytes match within 0.4% and no run had an xrun.

The spikes appear on both revisions at the same rate, so they are read as machine noise and not
as a cost of the change. The machine was not quiet enough to exclude a difference of a few percent.

## Verification

Local Windows build at e71b34f6 on 7fa18370, with the prebuilt native engine of the same
sources. 550 unit tests, the 28 headless routes of scripts/build-win.ps1 and the localization
check passed. The changed-file architecture check reports 9 keys, 0 above candidate limits.
DeviceChainView size fell from 2125 to 2124 and ModularView from 3490 to 3486.

The full smoke run stopped on this 8 GB machine with "Out of memory" after 3,196 checks, none
of them failed. The platform builds with the full smoke run passed in CI on macOS, Windows and
Linux at 79453f80 (run 51609922532).

After the review fix the unit tests, the headless routes, localization and the architecture check
ran again. All passed except four double-click checks of --detail-selection, which fail when the
machine is loaded. The test needs both clicks within 500 ms. Under the same processor load the
base failed too, at 744 ms between the clicks, and the candidate at 652 ms. Every run in which the
gap was measured below 500 ms passed on both revisions.

The parameter window fix is listed in CHANGELOG.md. No file-format change. No new dependencies or native edits.
