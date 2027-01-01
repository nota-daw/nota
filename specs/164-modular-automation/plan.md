# Implementation Plan: Automation timeline in Modular

**Branch**: `feat/164-modular-automation` | **Date**: 2027-01-01 | **Spec**: [spec.md](spec.md) | **Mockup**: [mockup.html](mockup.html)

## Summary

A new automation target, a field of a CV node, goes through the lanes' existing path: lane on the
track, compiled endpoint, write to the node's atomic. The one new piece of DSP is the phase of an
LFO whose rate is automated. In the app, the Arrangement's lane editor gets a second host: a
timeline under Modular's graph that shows several lanes of one track.

## Technical Context

**Language**: C++20 engine behind the C ABI, C# / .NET 10, Avalonia
**Storage**: project file (`AutomationLaneDto`), format v43; view state in the app settings
**Testing**: engine self-tests, `Nota.SmokeTest`, `Nota.UnitTests`, `Nota.ModularUiTest` (headless)
**Constraints**: no allocation, lock or I/O on the audio thread; no new ABI function

## Decisions

1. **Target `ModulatorParam = 8`**: `deviceIndex` is the modulator's *id*, `paramIndex` the
   `ModField`. Ids last as long as the node, so nothing is renumbered when nodes come and go.
   Deleting a node drops its lanes in the same snapshot, hence the same undo step.
2. **Values in the field's own units**, held to the range of the node's control. The engine owns
   the list of automatable fields and their ranges (`modulatorFieldRange`) and refuses the rest.
3. **Rate has two targets**, Hz and beats per cycle, as the node has two fields. Sync picks the one
   in force. Sync itself is not a target.
4. **LFO phase under a rate envelope** is the integral of the rate from the start of the song
   (`LfoRateCurve`): continuous, and the same in playback, after a seek and in an export. It is
   built on the authoring thread with the routing plan, as cubic pieces that meet the exact
   integral and rate at both ends; the audio thread does one binary search per control step.
   *Rejected*: a running phase accumulator (depends on where playback began); scaling the
   stateless formula (the phase leaps on every change).
5. **A constant tempo is not baked in**: cycles are kept per beat and scaled by the time of the
   beat, so a tempo change needs no rebuild. With tempo automation the map is integrated too.
6. **Value undo** gets a `ModulatorParam` kind, so turning a node's knob is an undo step like any
   other device's.
7. **Duplicating a track copies its CV nodes** and the cables that stay on the track. Until now they
   were left behind, which would leave copied lanes driving nothing.
8. **One lane editor.** Modular's timeline hosts `AutoEditor` through `IAutoRows`: one row (a
   `TrackVM`) per lane of the same track. Gestures, ranges, clipboard and drawing are shared code.
9. **Loading**: modulators get new ids on load, so saved lanes are mapped through the same id map as
   the CV links. The format version goes up; older projects are read unchanged.

## Constitution Check

AR-4…AR-7 hold: the plan and its curves are immutable snapshots; the audio thread writes node
atomics only. No dependency, no JUCE, no P/Invoke outside `Nota.Engine/Interop`. New engine code is
in focused files below 400 lines. Re-checked after design: pass.

## Structure

```text
src/native/nota.engine/modules/
  dsp/include/nota/dsp/rt/AutomationTypes.h          target 8
  engine/src/automation/LfoRateCurve.{h,cpp}         cycles of an automated LFO
  engine/src/automation/EngineModulatorAutomation.cpp  fields, ranges, rate, self-test
  engine/src/render/RenderRoutingPlan.{h,cpp}        endpoint and LFO list
src/managed/
  Nota.Engine/                                       target, field names and ranges
  Nota.Infrastructure/Persistence/                   id mapping, format v43
  Nota.Mcp/Tools/                                    cv_param target
  Nota.App/ModularTimeline*.cs                       the timeline
  Nota.App/ArrangementView.Automation*.cs            shared editor, CV targets in the menu
tests/                                               smoke, unit and headless UI checks
```
