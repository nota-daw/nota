<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug assessment for drawn bends ignored by hosted VST3 instruments

- Slug — `drawn-bend-hosted-route`
- Created — 2026-12-19
- Source — [Nota issue #1343](https://github.com/nota-daw/nota/issues/1343)
- Source host — `github.com` (allowlisted)
- Verdict — valid
- Severity — medium. A Bend curve drawn in the piano roll bends built-in synths (Volt), but the same note played through a hosted VST3 instrument (Vital, bend range 2 st) does not move in pitch; the curve is stored and drawn.

## Report and reproduction

With the Draw tool in the Bend lane, draw a curve under a note of a track whose instrument is a hosted VST3 (Vital) and play: the note sounds at its own pitch. The same clip on a built-in synth bends normally. A LILT take on the note bends the hosted instrument too, because that path stores a routing descriptor with the curve.

Reproduced end to end with the built VST3 render-probe fixture (`src/native/nota.engine/build/nota-render-probe_artefacts/Release/VST3`, scanned into a scratch catalog): one note, bend 48 st. With the route descriptor (route `NoteBendRoute.Encode(0, 48)`) the probe's rendered mean (DC encodes the first MPE member's pitch wheel) is about 0.177; the same bend curve without a route gives about 0.0004, the tone residual only (REPRODUCED). The probe encodes pitch wheel on MIDI channel 2; the standard route the fix writes is channel 1, so the stored descriptor is checked by the managed tests instead.

## Suspected paths

- `modules/engine/src/model/MidiClip.h` — `Note::route()` returns invalid (`packed == 0`) unless the note expression has both a Bend curve (dim 0) and a `BendRoute` point (dim 4).
- `modules/engine/src/render/RenderLiveMidi.cpp` — `noteExprEvents` emits events carrying that route; `playEvents` in `render/RenderHelpers.h` only sets `inst.eventRoute` when `packed != 0`.
- `modules/pluginhost/src/hosting/PluginInstrument.cpp` — `noteExpression` handles `ExprBend` only inside `if (eventRoute.valid())`; with an invalid route the bend is dropped silently (pressure only still reaches the plugin as poly aftertouch). `sendBend` converts semitones to MIDI pitch wheel `0xE0` (or CC) with `wheel = clamp(value / route.range(), -1, 1)`. Built-in synths apply `dim == 0` as semitones and ignore the route, which is why Volt works.
- `src/managed/Nota.App/PianoRollView.Expression.cs` — `WithCurve` (used by the expression lanes, inline bend, edit tools, Clear Bend) wrote only the edited dimension and preserved other dims; it never added a `BendRoute`. `PianoRollView.Vibrato.cs` (`ManualVibrato.Render`) and the LILT composers `ComposeLilt` (`PianoRollView.Lilt.cs`) and `ReflowStoredTake` (`PianoRollView.VibratoEdits.cs`) produce Bend curves without one as well; only the active LILT take wrote `state.Route`.
- Recorded expression (`recording/RecordingMidiFold.cpp`, `attachRecordedExpr`) stores only the audible dims 0..2, so a recorded bend also lacks the route.

## Root-cause hypothesis

Confidence is high. The managed expression store is the only writer of `BendRoute`; hand-drawn bends, manual vibrato and bypassed/removed LILT takes had no descriptor, so `Note::route()` was invalid and the hosted instrument never received a pitch wheel. The route must match the plugin's bend range: standard MIDI default is 2 semitones per side (RPN 0 default), so a bend with no route should store `NoteBendRoute.Encode(1, 2, -1)` — channel 1, pitch wheel, ±2 st — while a note that already has a route (LILT MPE `(0, 48, -1)`, chosen channel or CC) keeps it.

## Proposed remediation

Add `BendRouting` in `Nota.Application/Editing` (`StandardMidi`, `EnsureRoute`, `AddCurve`, `SortedWithRoute`): for a Bend curve with no `BendRoute` point it appends `(dim 4, beat 0, Encode(1, 2, -1))`, leaving an existing route alone. Call it from `WithCurve` and from `ManualVibrato.Render`, `ComposeLilt` and `ReflowStoredTake`; removing the bend keeps clearing all pitch data including the route. Cover it with unit tests for the helper and headless piano-roll checks that a drawn bend stores the route, an MPE route is kept, erase drops it, and manual vibrato stores it.
