# Quickstart: Mixer Devices Section on Strips

**Date**: 2026-12-21 · **Spec**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

Validation guide for the feature. Implementation lives in `tasks.md`.

## Prerequisites

- A macOS / Windows / Linux checkout of `develop` with the feature branch applied.
- `dotnet` 10 SDK (see `BUILD.md`).
- A project with: an instrument track (instrument + 1 MIDI effect + 2 audio effects), an
  audio track with 5 audio effects (one bypassed), a return bus with one effect, and a
  track with an audio-effect rack. The demo project in
  `specs/142-mixer-effects/mockups/effects.template.html` is a convenient starting point.

## Build

```bash
scripts/build.sh          # build + smoke test (the gate before any PR)
```

Headless UI checks (new `tests/Nota.ModularUiTest/MixerDevicesChecks.cs`):

```bash
dotnet run --project tests/Nota.ModularUiTest -c Release
```

Expected: all checks pass, including the Devices checks (row order, switch/dim sync,
scroll bounds, footer toggle, compact first-audio-effect, double-click routing).

## Manual validation

Open the Mixer docked, then as a pop-out window — behaviour must be identical.

1. **Rows and order (US1)** — On the instrument track the section lists: MIDI effect,
   instrument (name only, no switch), then the audio effects. On the audio track: the 5
   audio effects in chain order. The return bus shows its own effect. The Master strip has
   no Devices section.
2. **A/B (US1)** — Flip a switch: the row dims, the switch goes off, and the same device's
   power button in the Devices panel shows bypassed. Flip it back: both return (bypass is not an undo step). Flip the same
   device from the Devices panel or via MCP `set_device_bypass`: the Mixer row follows
   without a rebuild.
3. **Scroll (US2)** — Shorten the Mixer so only 2 rows fit on the 5-effect track: scroll
   inside the section reaches all 5 rows; the fader does not move; the dashed "Add
   device" slot stays pinned at the bottom.
4. **Hide / auto-hide (US3)** — Footer "Devices" toggle off: every strip returns to the
   pre-feature layout. Drag the Mixer shorter with it on: the section disappears before
   I/O and Sends; the fader keeps its comfort height.
5. **Open (US4)** — Double-click a built-in row: the Devices panel opens on that device.
   Double-click a plug-in row: its editor opens. Single-click: nothing happens. Click the
   dashed slot: the Devices panel opens to add a device. Flipping a switch opens nothing.
6. **Compact (US5)** — Footer "Compact" on: every strip shows a 14 px row with the first
   audio effect (or a dashed slot when there are no audio effects); all meters align.
   Flipping the shown switch bypasses that effect.

## Expected outcomes

- No engine, C ABI or dependency changes (`git diff` touches only `src/managed/Nota.App`,
  `src/managed/Nota.Application/Localization/en.json`, `tests/`, `CHANGELOG.md`,
  `FEATURES.md` and the mockup).
- `scripts/build.sh` passes; headless checks pass; `CHANGELOG.md` `[Unreleased]` carries
  an Added entry.
