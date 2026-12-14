<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Arturia MiniLab 3 with Mackie Control

[Issue #1211](https://github.com/nota-daw/nota/issues/1211) · 2026-12-14

## Nota context

A player wants to perform and control Nota on one USB keyboard without teaching each control. Extend the controller profiles from spec 051.

## User scenarios and testing

### US1 · Play and mix (P1)

With the DAW program selected, connect the keyboard and focus a device. Turning its eight knobs addresses device parameters and moving four sliders controls track levels. Playing keys and drum pads still records notes. A player can use existing Session MIDI Learn to assign a pad to a clip.

### US2 · Transport (P1)

With Mackie enabled, press Play and release it while recording MIDI. Playback is triggered once and no transport note enters the performance. Reconnecting restores the same profile choices.

### Edge cases

DIN Thru, ALV, other generations and unrelated numbered ports must remain untouched. A custom user mapping takes priority. HUI-only configurations require a manual protocol selection.

## Requirements

- FR-01 Recognize the main input on Windows and by descriptive USB names. Map the factory DAW program on channel 1 with pickup and allow existing mapping edits.
- FR-02 Recognize the separate Mackie input, including Windows input 3. Route it exclusively through existing Mackie Control with pickup for non-motorized controls. Preserve supported mixer, track and feedback behavior.
- FR-03 Leave notes and unrelated controls free on the performance input. Never assign a second transport action there.
- FR-04 Apply each fader movement once when the DAW and MCU inputs are both active. Preserve MCU faders when the keyboard is used as a standalone surface.
- FR-05 Turn the main encoder to jog while stopped or move between Session rows. Shift and turn to select adjacent tracks. Each message moves one step in either direction.

## Success criteria

All twelve DAW controls resolve in order. No key or pad notes are reserved by default. A Play press and release yields one action. The four Windows inputs resolve to exactly two profiles, including after reconnect.

## Assumptions

Use factory DAW settings and Mackie mode. Hardware-specific screen messages and custom LED programming need separate evidence. Verify actual feedback on the device before claiming it.

## US3 · Transport lights (P1)

In DAW mode with bank A visible and Shift released, the player can see transport state even when a mouse or computer keyboard changed it.

- FR-06 Show loop in amber on pad 4, stopped in white on pad 5, playing in green on pad 6 and recording in red on pad 7. Dim inactive pads. Keep loop and recording independent of playback.
- FR-07 Leave all notes playable and saved programs untouched. Restore neutral colors on release. Reapply current lights after reconnect or a pad refresh. Leave unrelated and ambiguous outputs alone.

Success means the four colors follow state changes within one controller tick, with no duplicate transport actions and no changes to pads 1–3 or 8. The controller may show its own legends while Shift is held.

## US4 · Read the MiniLab display (P1)

A player glancing at the keyboard should see the selected track and focused device, then the name and current value of a knob or fader being moved.

- FR-08 Show track and device changes on the MiniLab 3 main output. With no track selected identify Nota.
- FR-09 Show transient two-line text for a knob or fader with a readable name and normalized percentage reflecting the actual target, including during pickup. Restore the focus display after the gesture.
- FR-10 Bound message length and rate, sanitize unsupported characters, retry failed sends and release the display when the profile is disabled. Preserve pad lights, musical input and transport controls.

Success means a displayed parameter matches the value in Nota, and changing tracks clears stale parameter information without continuous MIDI traffic while idle.
