# Implementation Plan: Nota Transient — a built-in transient shaper

**Branch**: `670-transient-shaper` | **Date**: 2026-12-24 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/151-transient-shaper/spec.md` · Mockup: [mockup.html](mockup.html) · Issue [#670](https://github.com/nota-daw/nota/issues/670)

## Summary

A new built-in audio effect, kind 31 (`transient`), that changes the level of onsets (Attack) and
of what follows them (Sustain) without a threshold. Two pairs of envelope followers compare a
fast and a slow view of the same key level in dB, so the gain change does not depend on the input
level ([research R2](research.md#r2--detection-two-envelope-pairs-in-db)). A zero-latency
complementary split shapes only the lows or highs (R3); the key can come from another track
through the existing sidechain routing and has its own high-pass (R4); a soft clipper guards the
output (R5). The card follows the agreed mockup on the Compressor's `CardLayout` frame (R8), with
16 factory presets and an MCP profile (R9). No new C ABI function and no new dependency.

## Nota: Read Before Planning

- **Engine** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md) AR-4/5/6/7 and the native module gates.
- **UI** → [`DESIGN.md`](../../DESIGN.md) § Devices › Card layout and the `nota-design` skill.
- **The device** → the `nota-instrument` skill § 2 "Audio effects" registration checklist.
- **Everything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md).

## Technical Context

**Language/Version**: C++20 (engine device), C# / .NET 10 (catalog, card, presets, MCP, tests).

**Primary Dependencies**: existing only — `nota/dsp` (`SvfFilter`, `FastMath`, `BlockRamp`), Avalonia.
No new dependency.

**Storage**: device parameters persist generically through the base `Device` (kind + params) in
the project and user presets; factory presets in `FactoryPresetCatalog.cs`.

**Audio-Thread Impact**: new DSP on the audio thread. Parameters are `std::atomic<float>` read per
block; telemetry rings are fixed-size members written in place with an atomic write index; no
allocation, lock or I/O after construction (AR-6). The sidechain buffer arrives through the
existing `setSidechain` call before `process`. Zero latency (`latencySamples() = 0`) unless
Lookahead is on: then a fixed 20 ms, sized in `setSampleRate` ([research R10](research.md#r10--rise-and-lookahead-amendment-from-the-manual-test)).

**Testing**: Catch2 native tests (`tests/devices/test_devices.cpp` slug and factory, new
`test_devices_transient.cpp` for the DSP numbers); the smoke test (`TransientTests.cs`: layout,
clone, presets, render, MCP); `Nota.ModularUiTest` card checks (both sizes, both themes, every
tab); the design guard tests; the local architecture check on new and changed files.

**Target Platform**: macOS, Windows, Linux (same as the app).

**Project Type**: desktop app (native engine + managed UI).

**Performance Goals**: comparable to the Compressor: per sample four one-pole followers, two log
conversions, a smoothed gain; Focus Low / High adds four SVF stages per channel; key HP one or two
SVF stages per channel. Well under 1 % of one core per instance at 48 kHz.

**Constraints**: zero latency with Lookahead off (a fixed 20 ms with it on); stereo-linked gain; level-independent within 0.5 dB over a 20 dB
input change (SC-002); output ≤ full scale with Clip on (SC-004); card 700 × 260 / 260 × 260.

**Scale/Scope**: 13 parameters, 2 card views + S, 2 new custom-drawn views, 16 presets, 1 MCP
profile and skill.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | How |
|---|---|---|
| 0 Issue first | Pass | #670, milestone 0.66.1; scope matches the issue. |
| I Real-time safety | Pass | No alloc / lock / I/O in `process`; fixed rings; atomics for params and telemetry; sidechain via the existing per-block pointer. |
| II Boundary discipline | Pass | No C ABI change: generic device params, `scopeRead`, sidechain routing already cross it. New files under `modules/devices/src/effects/transient/` (PRIVATE). No JUCE. |
| III Licensing | Pass | SPDX header on every new file; no dependency. |
| IV Verification gate | Pass | Smoke test extended (`TransientTests`); native tests added. |
| V One logical change | Pass | One PR: the device, its card, presets, MCP profile, docs entries. |
| VI Docs in sync | Pass | CHANGELOG `[Unreleased]` + FEATURES.md (nota-features) in the same PR; the user manual (nota-docs) is a follow-up, as for recent devices. |
| VII Spec / mockup first | Pass | Mockup agreed, spec written, this plan. |
| VIII Rules not weakened | Pass | Nothing bends. |
| IX Native gates | Pass | Split into `TransientParams.h` / `TransientDetector.h` / `Transient.h` / `Transient.cpp`, each < 400 lines, public headers none (device is private to `devices`); `clang-format -i`; strict warnings. |

**Post-design re-check**: still passes — the design adds no ABI surface, no dependency, no
allocation path.

## Project Structure

### Documentation (this feature)

```text
specs/151-transient-shaper/
├── mockup.html          # agreed card mockup
├── spec.md
├── plan.md              # this file
├── research.md          # R1–R9 decisions
├── data-model.md        # parameters, telemetry, presets
├── quickstart.md        # how to check it end to end
├── contracts/
│   ├── parameters.md    # the persisted parameter layout (append-only)
│   ├── telemetry.md     # scopeRead layout shared by card, MCP and tests
│   └── mcp.md           # profile, readouts, skill
├── checklists/requirements.md
└── tasks.md             # /speckit-tasks
```

### Source Code (repository root)

```text
src/native/nota.engine/modules/devices/
├── include/nota/devices/DeviceIds.h          # + Transient = 31
├── src/DeviceIds.cpp                         # + {31, "transient"}
├── src/Registration.cpp                      # + regFx(AudioEffectKind::Transient, …)
├── CMakeLists.txt                            # + effects/transient/Transient.cpp
└── src/effects/transient/
    ├── TransientParams.h                     # param enum, names, ranges, defaults
    ├── TransientDetector.h                   # the two follower pairs, gate, gain law (R2)
    ├── Transient.h                           # Device subclass, telemetry layout
    └── Transient.cpp                         # process: key path, focus split, gain, clip, mix, telemetry
src/native/nota.engine/tests/devices/
├── test_devices.cpp                          # + slug / factory checks
├── test_devices_transient.cpp                # SC-001…SC-007 on synthetic hits
└── CMakeLists.txt                            # + nota_add_catch2_test(catch2_test_devices_transient …)

src/managed/
├── Nota.App/DeviceCards/Bodies/TransientDeviceBody.cs   # S / L card, Shape / Key tabs
├── Nota.App/Controls/TransientViews.cs                  # TransientShapeView, TransientKeyView
├── Nota.App/DeviceCards/DeviceCardFactory.cs            # + [31]
├── Nota.App/DeviceCards/Rack/RackCardView.cs            # + "Nota Transient" in RackDeviceNames
├── Nota.Application/Palette/BuiltinDeviceCatalog.cs     # + entry with semantic descriptor
├── Nota.Application/Palette/DeviceCategories.cs         # + Dynamics
├── Nota.Application/Controllers/DevicePageCatalog.cs    # + (Audio, 31, "transient")
├── Nota.Application/Controllers/DevicePages.json        # + builtin:fx:transient pages
├── Nota.Application/Localization/en.json                # + device.transient.* strings
├── Nota.Presentation/Racks/RackKeyParams.cs             # + [31] key params
├── Nota.Infrastructure/Audition/PresetAudition.cs       # + [31] name
├── Nota.Infrastructure/Persistence/FactoryPresetCatalog.cs  # + Section("Transient"), 16 presets
├── Nota.Mcp/Tools/DeviceTools.cs                        # + (31, "Nota Transient"), [ProfileRead] method, sidechain tool text
├── Nota.Mcp/Devices/Profiles/nota-transient.json        # profile
└── Nota.Mcp/Devices/Skills/nota-transient/SKILL.md      # device skill

tests/
├── Nota.SmokeTest/TransientTests.cs + Program.cs        # layout, clone, presets, render, MCP
├── Nota.SmokeTest/DesignTokenCheck.Browser.cs           # AudioEffect count 31 → 32
├── Nota.SmokeTest/SidechainPartTests.cs                 # include kind 31 where kinds are listed, if needed
├── Nota.ModularUiTest/TransientCardChecks.cs + DeviceTabsChecks.cs  # card in both sizes / themes / tabs
└── Nota.ArchitectureTests/Inventory/devices.tsv, shared.tsv  # rows for the new classes

CHANGELOG.md, FEATURES.md                                 # [Unreleased] entry, Built-in devices bullet
```

**Structure Decision**: the audio-effect registration path from the `nota-instrument` skill,
mirroring Nota Shifter (kind 30, the newest effect) for every registration site and the
Compressor (kind 1) for the sidechain key, telemetry and card frame. The other sites grep shows
for Shifter (`ShifterWave`, `ShifterCardChecks`, `LocalizationAllowList.txt`) get their Transient
twins only where a check requires them.

## Design notes

- **Signal flow per block**: key = sidechain buffer or input → Key HP → `max(|L|,|R|)` → detector
  (R2) → gain dB per sample → smoothed linear gain `g` → Focus (R3) applies `g` to the whole signal
  or one band → `× Gain` → Clip (R5) if on → Dry/wet with the input → output; Listen outputs the
  filtered key instead. Telemetry is written once per 1 ms point (R7).
- **Automation and edits**: parameters read once per block; Gain and Dry/wet glide across the block
  (`dsp::BlockRamp`, as the Compressor does) so automation has no zipper; Focus and Clip changes
  cross-fade over one block to avoid clicks (edge case).
- **Bypass / sleep**: `hasTail() = true`, `isIdle()` after a quiet hangover with the gain settled
  at 0 dB; `wake()` resets the followers so a fresh start has no burst (edge case).
- **Card**: L = `CardLayout.Large(["Shape", "Key"], …)`; Shape view = `TransientShapeView` with
  `KnobColumn(Attack, Sustain)`; right panel per tab: Detector (Speed, Release, Rule, Focus, Split,
  readout box) / Key (Source picker, Rule, Key HP, Slope; Listen in the head); `Output(Clip switch,
  Dry/wet 44, Gain)`; tab-bar extras: "Attack +x dB · Sustain −y dB". S = `CardLayout.Mini(shape
  view, null, Attack, Sustain, Gain, Dry/wet)`. Every control binds through `ctx.EditEffect(index)`
  (automation, MIDI learn, ⌥-click entry, undo).

## Complexity Tracking

No constitution violations.
