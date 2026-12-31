# Implementation Plan: LED screens that show what plays and what each knob does

**Branch**: `feat/led-screens` | **Date**: 2026-12-31 | **Spec**: [`spec.md`](spec.md)

**Input**: Feature specification from `/specs/163-led-screens/spec.md`; mockup [`mockup.html`](mockup.html)

## Summary

Give every track a Track entry and every Drum Rack a Pad page in the surfaces' device walk, bring groups into Nota Remote, read built-in instrument values in the card's units, and redraw the display pages so that each knob moves its picture. The work is managed code and the Remote page; the engine's existing readings are enough.

## Technical Context

**Language/Version**: C# / .NET 10; TypeScript and Svelte 5 for the Remote page

**Primary Dependencies**: none new

**Storage**: none new. Edited knob pages stay in the user's settings and are not migrated.

**Testing**: `tests/Nota.UnitTests`, `tests/Nota.SmokeTest` (`DisplayTests`, `RemoteTests`, `ControllerTests`), the web project's check and tests

**Target Platform**: Windows, macOS, Linux; phones through the Remote page

**Project Type**: desktop app with a phone page

**Performance Goals**: pictures at spec 114's rate; nothing is sent when the frame has not changed

**Constraints**: 128 × 48 dots, 16 levels, RLE4 frames; no audio-thread work

**Scale/Scope**: 107 default pages, plus the Track entry and the Pad page

## Constitution Check

- **C ABI boundary**: no new imports. All reads go through `Nota.Engine` capabilities.
- **Audio thread**: untouched. Pictures are drawn from snapshots on the caller's thread, as today.
- **Dependencies**: none added.
- **Files**: new files carry the SPDX header; the display code stays split by device family.
- **Tests**: the smoke test is extended with the Track entry, the Pad page, groups and the share of knobs that move their picture.

## Design

### Device walk (`Controllers/DeviceWalk.cs`)

- `FocusSection.Track` is a new section. `DeviceWalk.For` puts a **Track** entry first, with volume, pan and sends; more sends give more pages. It exists only on the surfaces (phone and on-screen controller). Hardware controllers already have volume, pan and send modes, so their device focus never uses it.
- A Drum Rack gets a **Pad** page before its stored pages, also on the surfaces only. `WalkedDevice.ExtraPages` says how many pages come before the stored ones, so a page number shared with the app or the hardware is shifted by it.
- New `ControlParamKind`s: track volume, pan and send; pad volume, pan, tune, decay and instrument parameter. Track kinds use the mixer's undo targets and automation lanes.
- `DeviceWalk.Landing` picks the device a track opens on: the instrument, else the Track entry.

### Shown pad (`Controllers/PadFocus.cs`)

Watches the rack's pads and remembers the one that sounded last. A knob gesture, and the two seconds after it, hold it still. The host owns one per surface: every phone has its own, so a pad held on one phone does not stop another. A phone's hold ends five seconds after its last move, because its release can get lost.

### Values (`Controllers/InstrumentUnits.cs`)

A table from instrument kind and parameter id to a formatter, with the same maps as the device cards. `ControlParams.Text` and `DisplayParams` both use it, so the knob, the header and the picture agree.

### Pictures (`Displays/`)

- `DisplayRenderer.Render` draws the strip on every page.
- Shared parts: a named value grid (two rows of four, in knob order) and a side column for knobs whose effect the graph cannot show.
- New pages: Track (audio, instrument, group) and Pad. Redrawn pages follow the mockup.
- `DevicePages.json` gets Twin's eight pages and the changes the mockup lists.

### Nota Remote

- The state carries groups and each track's parent, so the list can put a group above its indented members.
- Choosing a group on Keys or Pads opens Macros.
- Older pages that read the flat macro list do not get the Track entry in it.

## Project Structure

```text
src/managed/Nota.Application/Controllers/   walk, parameters, shown pad, units, default pages
src/managed/Nota.Application/Displays/      widgets, renderer, pages
src/managed/Nota.Remote/                    track list, device walk, parameter edits
src/managed/Nota.App/OnScreenController/    device steps, knobs
src/managed/Nota.Presentation/OnScreenController/
src/web/remote/src/                         track list, group handling
tests/Nota.UnitTests/, tests/Nota.SmokeTest/
```

## Decisions

| Decision | Why | Alternative left out |
|---|---|---|
| Track entry and Pad page on the surfaces only | Hardware has its own volume, pan and send modes, and its page numbers are stored per device | Adding them to the stored pages would shift pages that users have edited |
| Units in the managed app | Built-in instruments give no text through the ABI, and the maps already live in the card code | A new ABI function for every instrument |
| Pads that hold a synth show the rack's peak for that pad over time | The engine has a peak per chain and no scope per chain | A new audio-thread tap for a small picture |
| One pull request | The user asked for the whole feature carried through to a pull request | Several pull requests in story order |
