<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Implementation Plan: Splash line art

**Date**: 2026-12-23 | **Spec**: [`spec.md`](spec.md) | **Mockup**: [`mockup.html`](mockup.html)

## Summary

The composer in `Theme/SplashArt/` is rewritten as a port of the agreed mockup: a version (and a
date) becomes a scene of polylines and fades that name track colours. The view draws it from the
live palette. **No engine, ABI, settings or project-format change.**

## Technical Context

**Language**: C# / .NET 10, Avalonia; no new dependency. **Audio-thread impact**: none.

**Testing**: `tests/Nota.SmokeTest` (`SplashArtTests`, design checks), `tests/Nota.ModularUiTest`
(`--startup`, `SplashChecks`), `tests/Nota.ArchitectureTests`

## Constitution Check

0 Issue: waived by the maintainer. I–III, V, IX: pass (no native code, no import, no dependency).
IV: tests below. VI: CHANGELOG, FEATURES, DESIGN.md; the user docs do not describe the splash.
VII: mockup agreed, this spec.

## Decisions

- **R1 A scene without colours.** Lines hold two track-colour indices and a mix; the view resolves
  them in `Render`. The smoke test links the composer without Avalonia, as before.
- **R2 One shape function per kind.** `shape(u, t)` gives the point at u along line t. The bundle
  samples it and `Fit` scales the result, so no kind repeats the placing.
- **R3 The kind is arithmetic, not random.** `(major + 7 · minor + 3 · patch) mod 8`: both steps are
  coprime to 8, so patches always differ and all eight kinds come round. *Rejected*: a random pick,
  which repeats one time in eight.
- **R4 The season is a function of the date.** `Compose(version, today)`; the window passes the
  local time once. Tests and the review sheet pass any date. *Rejected*: a build-time switch, which
  would need a release in January to end the season.
- **R5 A separate random stream for the gradient**, so tuning it never changes a release's lines.
- **R6 The mockup is the reference.** The random stream is drawn in the mockup's order, and the
  smoke test pins one scene of each of the twelve kinds to numbers taken from it.

## Files

New: `SplashRandom.cs`, `SplashGround.cs`, `SplashHolidayComposer.cs` in
`src/managed/Nota.App/Theme/SplashArt/`, `tests/Nota.ModularUiTest/SplashChecks.cs`. Changed: the
rest of that folder, `SplashWindow.cs`, `tests/Nota.SmokeTest/SplashArtTests.cs`.
