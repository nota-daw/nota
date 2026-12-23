<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug fix for drawn bends ignored by hosted VST3 instruments

- Slug — `drawn-bend-hosted-route`
- Source — issue #1343

## Change

`src/managed/Nota.Application/Editing/BendRouting.cs` (new):

- `StandardMidi` = `NoteBendRoute.Encode(1, 2, -1)` (channel 1, pitch wheel, ±2 semitones per side, the MIDI default).
- `EnsureRoute(points)` appends that descriptor at beat 0 when the list holds a Bend point and no `BendRoute` point; an existing route is left untouched and a list without a Bend gets nothing.
- `AddCurve(points, dimension, curve)` adds a curve's points and calls `EnsureRoute` when the dimension is Bend.
- `SortedWithRoute(points)` calls `EnsureRoute` and returns the points ordered by dimension, the shape the expression store expects.

Call sites in `src/managed/Nota.App`:

- `PianoRollView.Expression.cs` — `WithCurve` calls `BendRouting.AddCurve` instead of appending the curve inline. This covers the Bend/Pres/Slide lanes, the inline bend in the note grid, the edit tools, double-click and Clear Bend.
- `PianoRollView.Vibrato.cs` — `ManualVibrato.Render` returns `BendRouting.SortedWithRoute(result)`; manual vibrato stores a Bend curve, so it gets the standard route.
- `PianoRollView.Lilt.cs` (`ComposeLilt`) and `PianoRollView.VibratoEdits.cs` (`ReflowStoredTake`) return `BendRouting.SortedWithRoute(result)` so a bypassed or removed LILT take that restores an authored bend keeps a route instead of dropping it.
- `IsPitchData` already classifies `BendRoute` as pitch data, so erasing the bend still clears the route with the rest of the pitch data and leaves `ExpressionId = 0`.

`CHANGELOG.md` `[Unreleased]` and `FEATURES.md` (MPE lanes and pitch expression) describe the new behaviour.

## Why

`Note::route()` needs a Bend curve and a `BendRoute` point; `PluginInstrument::noteExpression` drops the bend when the route is invalid. The native side already emits the pitch wheel through one shared path for all hosted formats (JUCE VST3/AU and the clean-room VST2 backend forward the raw MIDI bytes), so only the managed writer was missing. Putting the rules in `Nota.Application` keeps the change testable in `Nota.UnitTests` and keeps `PianoRollView` at its architecture SIZE baseline (the calls replace existing lines).
