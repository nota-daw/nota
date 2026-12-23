<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Implementation plan

Use two format 1 JSON files in Nota.App/Controllers/Profiles, embedded by the existing wildcard. ProfileMatcher breaks name ties by filename, so the Arturia MCU entry precedes generic Mackie while user profiles retain priority. Leave the native engine, audio thread, ABI, settings schema and dependencies unchanged.

## Verification

Exercise ProfileLoader, ProfileMatcher, RoleRouter and McuCodec in managed tests against the actual files. Retain the existing shipped-profile smoke check. Follow quickstart.md for physical validation. Update FEATURES.md and CHANGELOG.md together.

## Constitution check

Issue #1211 covers both ports. No new libraries, real-time work, UI strings or persisted types.

## Windows feedback

WinMM exposes MIDIIN3 and MIDIOUT3 with different RtMidi indices. On device changes, resolve an unpaired MiniLab 3 control port only if exactly one matching input and output exist. Prefer native output UIDs and leave ambiguous pairs silent. Keep the identity handshake on native pairs only.

Filter the four mirrored MCU faders before surface actions when the main MiniLab profile is active. Keep the raw MCU codec unchanged for other devices.

## Encoder navigation

The MiniLab sends 65 clockwise and 62 counterclockwise on CC 28 and shifted CC 29. Use a direction-only offset mode so the asymmetric values produce symmetric steps. Preserve the existing magnitude-sensitive offset mode for other profiles and round-trip the new mode in profile edits.

## Transport feedback

Use temporary DAW bank A RGB SysEx on the main MIDI output. Read actual transport and recorder flags from the existing managed feedback tick. Keep MCU commands on the separate MCU port. Cache sent colors per controller, retry failures and refresh at one-second intervals because pad presses and bank changes can clear temporary colors. Reset the cache on output changes. No native, audio-thread, ABI or dependency changes.

## OLED feedback

Keep one display state per MiniLab main port. Send the DAW connection message before text. Update the idle view from controller focus. Capture the last applied physical knob/fader target and read it back on the feedback tick. Limit to 20 text updates per second, show the latest value for 1.5 seconds and return to track/device details. Use short printable ASCII with a fallback for unsupported characters. Reset state when the output changes. No work on the audio thread.
