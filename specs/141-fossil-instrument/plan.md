# Implementation plan

C++20 devices module registers kind 21 and exposes a track constructor through the pure C ABI. Keep fixed voices, bounded oscillator work and atomic normalized parameters. Use the existing plugin parameter persistence, automation and controller paths. Analyse audio outside render, publishing only compact timbre data via DeviceEditTarget. Avalonia uses shared instrument shell and token-based graphs. No new dependencies. Test deterministic output and round trips through engine and managed tests. Boundary, licensing and realtime checks apply under the Nota constitution.

## Boundaries

- Register the stable slug `fossil` in DeviceIds and the creation factory in Registration. TrackCollection calls `nota_engine_add_fossil_track` through Nota.Engine.Interop. Racks instantiate the registered kind directly.
- FossilModel analyses a bounded copy of a clip's mono source region when a musician explicitly selects it. The editor validates the clip and sample before reading. InstrumentEdit.WriteParameters publishes the profile as one undo group. A label tag is never an audio reference.
- The render path uses sixteen fixed voice slots, ADSR, a shared sine recurrence with Nyquist suppression, deterministic per-note noise and stereo SVF. No allocation, file access or locks in note and render callbacks. State blobs and clones are built outside render.
- The application catalog, controller pages, rack menus, preset audition, remote names and Assistant slugs use the same kind. Only the compact view flag is editor state. The cards share the standard header, MIDI learn, automation and parameter gestures.

## Verification

Native tests exercise the registered instrument in isolation. Managed tests exercise real tracks, audio capture, user and factory presets, MIDI and project recall. Headless Avalonia tests open the device chain and visit Sources, Envelope, Modulation and S in both Studio themes. Review size and dependency checks against the develop baseline.

## Playtest revision

Reuse VoiceExpr and GlobalExpr with the engine smoothing coefficient. Velocity controls attack and overtone balance. Pressure swells the voice, slide moves between spectra and the wheel adds vibrato. Let the upper spectrum move independently of the fundamental. Retain all 75 parameter slots and keep expression transient. Author 21 additional patches using the existing preset catalog. Check each preset against native IDs, render it and test voice isolation and deterministic reset.

Group clips under Arrangement track headers and use project time for each row. Resolve source hints in the card, including legacy hints when unique. Keep the existing profile layout and audio path. Exercise the real flyout with duplicate names in the headless card test.
