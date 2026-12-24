<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Implementation Plan: The clip's wave as it sounds

**Date**: 2026-12-23 | **Spec**: [`spec.md`](spec.md) | **Mockup**: [`mockup.html`](mockup.html)

## Summary

One small type, `ClipLoudness`, answers how loud a clip is at a beat: ADSR × Volume, as the engine
multiplies them. The editor and the arrangement scale their peaks by it. The ADSR tab becomes an
entry of the envelope list, and the Tinted clip gets a filled band. **No engine, ABI or
project-format change.** It builds on specs/146 (`ClipEnvelopes`, `ClipEnvelopeEditor`).

## Technical Context

**Language**: C# / .NET 10, Avalonia; no new dependency. **Audio-thread impact**: none.

**Testing**: `tests/Nota.UnitTests/Editing`, `tests/Nota.ModularUiTest` (`--envelope-editing`),
`tests/Nota.SmokeTest` (`--envelope-editing`, design checks), `tests/Nota.ArchitectureTests`

**Constraints**: `AudioClipEditorView`, `ArrangementView` and `MainWindow` are at their ceilings in
`tests/Nota.ArchitectureTests/Baseline.json`, so new code goes into small types.

## Constitution Check

0 Issue: [#1456](https://github.com/nota-daw/nota/issues/1456). I–III, V, IX: pass (no
native code, no new import, no dependency). IV: tests below. VI: CHANGELOG, FEATURES, DESIGN.md,
user docs. VII: mockup agreed, this spec.

## Decisions

- **R1 One formula.** `ClipLoudness.At(beat, …)` uses `ClipAdsrEditing.GainAt` and a binary search
  over the points with `AutomationCurve`. The render path does the same maths, checked in the
  smoke test against rendered audio. *Rejected*: shaped peaks from the engine; an ABI change, and
  a re-read of the peaks for every pointer move.
- **R2 Loops.** The engine reads Volume at the position in the material and the ADSR at the
  position in the clip (`RenderAudioClips.cpp`, `mixLoopedAudio`), so `At` takes both.
- **R3 The editor's envelope axis is the played region** (the ADSR's frame), and Envelope mode
  zooms to it. *Rejected*: hiding the rest of the sample; zooming out still shows it.
- **R4 Live on the arrangement.** The editor hands its current shape to
  `ArrangementView.ShowShape`, which sets it on the clip's view model and repaints. A full refresh
  per pointer move would re-read every clip.
- **R5 ADSR in the list.** The editor keeps its internal ADSR mode; the Envelope tab returns to
  whichever entry was picked last. The gestures are untouched.
- **R6 The band** reuses the Solid style's clipping. A selected clip insets it by the outline's
  width, so the outline stays whole. The ADSR frame starts under it, which moves the hit areas too.

## Files

New: `Nota.Application/Editing/ClipLoudness.cs`, `Nota.App/ClipEditorLink.cs`,
`Nota.App/ClipEditor/AdsrChoice.cs`, their tests. Changed: `AudioClipEditorView.cs`,
`EnvelopeMenus.cs`, `ClipEnvelopeEditor.cs`, `ClipEnvelopes.cs`, `ClipToolPalette.cs`,
`ArrangementView.LaneControl.cs`, `StereoWaveforms.cs`, `MainWindow.Detail.cs`, `en.json`, docs.
