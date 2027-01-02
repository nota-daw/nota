# Implementation Plan: Controller screen in Nota Remote

**Branch**: `feat/remote-controller` | **Date**: 2027-01-02 | **Spec**: [`spec.md`](spec.md)

**Input**: [`spec.md`](spec.md), [`mockup.html`](mockup.html)

## Summary

A new screen on the phone page that reuses the Macros state and the LED frames, with a playing surface under them. The server learns to hold several knobs per phone and to take pitch, modulation and Sustain. The tabs become four.

## Technical Context

**Language/Version**: C# / .NET 10; TypeScript and Svelte 5

**Primary Dependencies**: none new

**Storage**: the phone's own preferences; nothing in the project

**Testing**: `tests/Nota.SmokeTest/RemoteTests.cs`, the web project's tests and type check, a run in a browser against the stand-in Nota

**Target Platform**: phones and tablets through the page Nota serves

**Performance Goals**: notes and wheels go to the engine from the socket thread; display at spec 114's rate

**Constraints**: no new engine code, theme tokens only

## Constitution Check

- **C ABI boundary**: no new imports. Wheels use the existing `Midi.SendTrackController`. A pad's knobs get a mix-gesture
  target of their own (`NOTA_MIX_PAD_PARAM`): a copy of the rack cannot tell two knobs held at once apart.
- **Audio thread**: untouched.
- **Dependencies**: none added.
- **Tests**: smoke tests cover held knobs, wheels and their release; web tests cover the layout at every size.

## Design

### Nota (`src/managed/Nota.Remote`)

- `RemoteClient` holds one `KnobTouch` per knob instead of a single drag: the parameter, its device, whether it is stale, and whether it has its undo step. The phone's hold on a Drum Rack pad ends with its last held knob.
- `RemoteHub.ShowsDevicePage(screen)` is true for Macros and Controller, and replaces the checks for `"Macros"`. Going between the two keeps device and page.
- `RemoteHub.Wheels.cs`: takes `wheel` on the socket thread, remembers the track of each value, repeats held wheels on the tick so that a take records them, and lets go as the contract says.
- Following: a controller's move to another track takes the phone along on both screens. Only Macros also catches up when it opens, because Controller is a screen to play on.

### Phone page (`src/web/remote`)

- `lib/controller.ts`: the layout for a width and height, and the notes of each surface. Plain functions with tests.
- `lib/knobs.svelte.ts`: knob touches by pointer, shared by Macros and Controller.
- `screens/Controller.svelte`, with `components/PlaySurface.svelte` (keys, pads, scale, chords) and `components/Wheels.svelte`.
- `lib/types.ts`: `TABS` and `MORE`; `App.svelte` draws the tabs and the side list from them. The menu sheet gets the screens and Follow the controller; the header loses its menu button.

## Decisions

| Decision | Why | Alternative left out |
|---|---|---|
| A `wheel` message | `cc` needs control access and has seven bits; wheels belong to playing | Reusing `cc`, which has no pitch bend |
| Nota lets go of bend and Sustain itself | A phone that loses its link cannot | Trusting the phone |
| Macros and Controller share touch code | One set of rules for held knobs | A second copy |
| Keys' expression and Pads' Repeat stay on their screens | Agreed mockup | Adding them to a screen short of room |
