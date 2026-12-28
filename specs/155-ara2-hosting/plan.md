# Implementation Plan: ARA2 plug-ins on audio clips

**Branch**: `feat/668-ara2-hosting` | **Date**: 2026-12-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/155-ara2-hosting/spec.md`, [`mockup.html`](mockup.html), [`windows-trial.md`](windows-trial.md)

## Summary

A hosted VST3 with an ARA factory gets an ARA document next to its plug-in instance. The engine keeps that document in step with the track: after each published edit it derives the wanted regions from the track's audio clips and applies the difference. An edited clip carries a small shared link that names its edited version, so moves, trims, splits, undo and saving need no ARA code of their own.

On the audio thread the plug-in renders the clips it has analysed, and the engine applies each clip's gain, fades and envelopes to its output. Clips it has not analysed play as before. The editor is a JUCE component parented into the card or the panel through Avalonia's `NativeControlHost`.

## Technical Context

**Language/Version**: C++20 (engine), C# / .NET 10 (app)

**Primary Dependencies**: JUCE 8.0.14 (its ARA hosting classes), Avalonia 12.2.2; **new**: ARA SDK 2.3.0 (`ARA_API`, `ARA_Library`, Apache-2.0)

**Storage**: project file: one new optional clip field; the ARA archive travels inside the plug-in's state

**Testing**: Catch2 (`tests/pluginhost`, `tests/engine_cpp`), `Nota.SmokeTest`, `Nota.ModularUiTest`, and an ARA test plug-in built with the engine

**Target Platform**: Windows and macOS; on Linux the editor opens in its own window

**Project Type**: desktop app (native engine, C ABI, managed app)

**Performance Goals**: no measurable change for tracks without an ARA plug-in; no allocation or lock on the audio thread

**Constraints**: AR-4 to AR-7; JUCE and ARA types stay inside `modules/pluginhost`

**Scale/Scope**: tracks with up to hundreds of clips, sources up to hours long, read in blocks

## Constitution Check

| Principle | Status |
|---|---|
| 0 Issue first | nota-daw/nota#668 |
| I Real-time safety | Pass. The document is changed only on the message thread. The audio thread reads atomics and buffers sized in advance. See [research.md](research.md) R4, R5 |
| II Boundaries | Pass. `dsp` gets an ARA-free capability interface; ARA and JUCE types stay in `pluginhost`; the app sees new C functions only |
| III Licensing | Pass. Apache-2.0 is compatible with AGPL-3.0. Rows in `LICENSES/third-party.md`, licence text, Nix pin |
| IV Verification | Native tests, smoke test and UI test extended |
| V One change per PR | One feature, one PR |
| VI Documentation | CHANGELOG, FEATURES, user manual |
| VII Mockup and spec first | Done |
| VIII Rules not weakened | No exceptions asked for |
| IX Native gates | New focused files, `clang-format`, strict warnings |

Checked again after the design: no violations.

## Project Structure

```text
specs/155-ara2-hosting/
├── spec.md, mockup.html, windows-trial.md
├── plan.md, research.md, data-model.md, quickstart.md
├── contracts/c-abi.md
└── tasks.md

src/native/nota.engine/
├── cmake/dependencies.cmake                      ARA SDK
└── modules/
    ├── dsp/include/nota/dsp/AraContracts.h       IAraPlayer and plain structs
    ├── dsp/include/nota/dsp/Device.h             araPlayer()
    ├── pluginhost/src/ara/                       document, archive, editor view
    ├── pluginhost/src/hosting/PluginEffect.*     owns the document, mixes its output
    ├── pluginhost/tests/AraProbe.cpp             test plug-in
    ├── engine/src/ara/AraOps.{h,cpp}             clips → regions, links, readiness
    ├── engine/src/render/RenderAraClips.cpp      gain curve and as-recorded clips
    ├── engine/src/model/Track.h                  AudioClip::ara
    └── c_abi/                                    nota_ara_*

src/managed/
├── Nota.Engine/                                  AraPlugins.cs, Interop/NativeMethods.Ara.cs
├── Nota.Infrastructure/                          project field, export and freeze wait
└── Nota.App/                                     card, panel, own window, menu, clip marks

tests/                                            native, smoke, headless UI
```

**Structure Decision**: ARA code sits beside the existing hosting code, in new files, so that it overlaps as little as possible with nota-daw/nota#1538.

## Order of work

1. Dependency, test plug-in, ARA document (US1 base)
2. Clips → document, rendering, saving (US1, US3, US4)
3. C ABI, managed API, export wait
4. Editor in the card, the panel and its own window (US2)
5. Clip menu, marks, Warp section, missing plug-in (US1, US4, US5)
6. Notes to MIDI (US6)
7. Documentation, all gates, pull request

## Risks

| Risk | Answer |
|---|---|
| nota-daw/nota#1538 (CLAP) is not merged | Work goes ahead on `develop` in new files; whichever lands second resolves the overlap in `PluginEffect` and `IHostedPluginInstance` |
| Real plug-ins behave differently from the test plug-in | OpenVoxTuner is loaded too. Melodyne needs a manual check, which the PR must state |
| macOS cannot be tried on this machine | CI builds it; the PR says what was not run |
| Regions can be added only while the plug-in is not rendering | R5: the clip plays as recorded for that moment |

## Complexity Tracking

No violations.
