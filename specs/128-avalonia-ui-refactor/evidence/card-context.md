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

A full native build of another checkout started on the same machine during play 3 and took
every core. Both revisions show it, so that pair says nothing about the change. It has to be
repeated on a quiet machine before this package is accepted.

## Verification

Local Windows build at e71b34f6 on 7fa18370, with the prebuilt native engine of the same
sources. 550 unit tests, the 28 headless routes of scripts/build-win.ps1 and the localization
check passed. The changed-file architecture check reports 9 keys, 0 above candidate limits.
DeviceChainView size fell from 2125 to 2124 and ModularView from 3490 to 3486.

The full smoke run stopped on this 8 GB machine with "Out of memory" after 3,196 checks, none
of them failed. CI runs it on every platform.

No user-visible or file-format change. No new dependencies or native edits.
