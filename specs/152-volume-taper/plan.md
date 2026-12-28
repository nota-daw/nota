# Implementation Plan: Volume fader taper

**Branch**: `feat/452-volume-taper` | **Date**: 2026-12-26 | **Spec**: [spec.md](spec.md)

## Summary

`FaderScale` already maps gain to position for the Stereo Map, and its comment says the
strip fader shares it, but `VFader` and `MiniFader` each do their own linear maths. Make
`FaderScale` the one mapping, change it to the cube law, and use it in all three.

## Technical Context

**Language/Version**: C# / .NET 10, Avalonia

**Primary Dependencies**: no new ones

**Storage**: none; volumes are still stored as linear gain

**Audio-Thread Impact**: none, UI only

**Testing**: `tests/Nota.ModularUiTest` (headless Avalonia), the smoke test through `scripts/build-win.ps1`, `tests/Nota.ArchitectureTests`

## Approach

- **`Controls/FaderScale.cs`** (moved out of `StereoMapView.cs`): `Max`, `Frac` (cube root), `Gain` (cube), and `Moved(a, b)`, true when two gains stand more than 0.1% of the travel apart.
- **`MiniFader`**: an opt-in volume scale. It is also the sends' and quantize's slider, so linear stays the default. The value stays a gain; drag, fill, line and `EntryField` go through the scale.
- **`VFader`**: always a volume, so it always uses `FaderScale`.
- **Drags** work on the position, not the gain, and the "nothing changed" guard compares positions. The present 1e-4 guard on gain would swallow fine steps near silence.
- **Following**: the header, footer, Session, Mixer, Master and Cue refreshers compare gains against 1e-3. On the new scale that leaves a fader up to 9% above the bottom after a fade, so they use `FaderScale.Moved`.
- **Stereo Map**: `VolY` and its grid already go through `FaderScale`; only the class moves.

**Order**: #1520 rewrites the drag code of `MiniFader` and `VFader`. Implementation starts from `develop` after it merges, and keeps its Esc behaviour: a cancelled drag restores the exact gain.

## Constitution Check

Issue #452 exists; the mockup is agreed; no audio-thread, ABI, native or dependency change; one logical change. Pass.
