<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Implementation Plan: Envelope editing you can move, hear and bend

**Branch**: `feat/145-envelope-editing` | **Date**: 2026-12-23 | **Spec**: [`spec.md`](spec.md)

**Input**: [`spec.md`](spec.md), [`mockup.html`](mockup.html) (agreed 2026-12-23)

## Summary

Three gestures over what already exists. Moving an automation range and hearing a clip
envelope live need **no engine change**: the engine's undo group already merges many writes
into one step and can be cancelled without leaving one (specs/127). Curved ADSR stages add three
numbers to the clip ADSR, from the engine model through the C ABI and the project file to the
two views that draw it. Decisions and rejected alternatives: [`research.md`](research.md).

## Technical Context

**Language/Version**: C++20 (engine), C# / .NET 10 (managed app)

**Primary Dependencies**: none new

**Storage**: project file, format 38 → 39 (optional curve amounts on the clip ADSR)

**Audio-Thread Impact**: `ClipAdsr::gainAt` evaluates `expm1` for a bent stage, as a bent
envelope segment already does; a straight stage keeps its current arithmetic exactly. No
allocation, lock or I/O (AR-6). Every edit publishes an immutable snapshot (AR-5).

**Testing**: `tests/Nota.UnitTests` (range maths, live edit, ADSR shape), `tests/Nota.SmokeTest`
(engine shape, persistence, live envelope during playback), `tests/Nota.ModularUiTest`
(`--envelope-editing`: the real views driven by pointer), native `engine_cpp` / `c_abi` tests

**Target Platform**: Windows, macOS, Linux desktop

**Project Type**: desktop app

**Performance Goals**: an envelope change heard within 100 ms (SC-003); no dropouts (SC-004)

**Constraints**: architecture ceilings in `tests/Nota.ArchitectureTests/Baseline.json` may only
fall, so new logic goes into new small types

**Scale/Scope**: about 12 changed files, 7 new source files

## Constitution Check

| Principle | Status |
|---|---|
| 0 Issue first | #264, #117 (in part), #319 |
| I Real-time safety | Pass: pure arithmetic on the audio thread, snapshots for edits |
| II Boundaries | Pass: `NotaClipAdsr` grows in the C ABI; P/Invoke stays in `Nota.Engine/Interop` |
| III Licensing | Pass: SPDX headers, no dependency |
| IV Verification | Smoke, unit, UI and native tests extended |
| V One logical change | One theme (envelope editing) in three independent stories; the maintainer asked for one pull request |
| VI Docs | CHANGELOG, FEATURES.md, Shortcuts, user docs EN + RU |
| VII Spec and mockup first | Done |
| IX Native gates | `clang-format`, strict warnings, header sizes unchanged in kind |

Re-checked after design: no violations.

## Project Structure

### Documentation (this feature)

```text
specs/145-envelope-editing/
├── mockup.html  spec.md  plan.md  research.md  data-model.md  quickstart.md
├── contracts/clip-adsr-abi.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/native/nota.engine/modules/
├── engine/src/model/Track.{h,cpp}              # ClipAdsr curves and gainAt
├── engine/include/nota/engine/Types.h          # public ClipAdsr
├── engine/src/clips/{ClipHelpers.h,ClipPersistenceOps.cpp}   # split, sanitising
└── c_abi/{include/nota/nota_engine.h,src/nota_engine_clip.cpp}
src/managed/
├── Nota.Engine/                                # ClipAdsrSettings + wire struct
├── Nota.Application/Editing/
│   ├── AutomationRangeShift.cs                 # new: pure range maths
│   ├── LiveEnvelopeEdit.cs                     # new: one cancellable live gesture
│   ├── EnvelopeLine.cs                         # new: Line tool maths moved out of the view
│   └── ClipAdsrEditing.cs                      # gain, line hit test, bend
├── Nota.Infrastructure/Persistence/            # DTO, format 39
└── Nota.App/
    ├── ArrangementView.AutoRangeMove.cs        # new: the range gesture and its drawing
    ├── AdsrGesture.cs                          # new: one ADSR drag, shared by both views
    ├── Controls/CurveCell.cs                   # new: the Curve value
    ├── ClipAdsrKit.cs, ArrangementView.{AutoEditor,LaneControl}.cs
    └── AudioClipEditorView.cs, ClipEditorView.cs
tests/  Nota.UnitTests/Editing, Nota.SmokeTest, Nota.ModularUiTest/EnvelopeEditingChecks.cs
```

**Structure Decision**: maths that needs no view goes to `Nota.Application/Editing`, where it is
unit-tested. Views keep pointer handling and drawing.

## Complexity Tracking

None.
