# 035 · Separate MIDI editor lookup from card size mapping

Base c9ae7e953, implementation 824b249a0. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

At c9ae7e953 the MIDI factory switched on the kind and the header searched
parameter names while constructing controls. MidiDeviceCardFactory now owns
lookup. MidiCardSize owns presentation order and the exact View match.

- M1 · MidiCardsChecks resolved 0–5 to Arp, Chord, Scale, Length, Velocity and
  Random respectively and 7 to Custom. MidiCardsTests verified S/L/XL round trips,
  invalid selection fallback, the last exact View even before trailing parameters,
  case mismatch, partial matches and an empty list.
- M2 · For −1, 6 and 999 the generic body built the expected knob count on a
  populated arpeggiator. Before and after parameter arrays matched and no undo
  command appeared.

The shared interface, six device bodies, generic controls, chord note and velocity
model retain their own parameter ranges, labeling and edits. Header storage still
uses the existing device API. No architecture ceiling needed adjustment.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/51018818832) passed on Linux.

Local checks passed for 324 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (0 keys, 0 above candidate limits).
The combined 033–037 check on develop 90cd7d9ea passed 327 unit tests and the
architecture self-test, with 37 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The arm64 base build and smoke passed with NOTA_UNIVERSAL_BINARY=OFF. The original --device-tabs and --imports routes also passed on the base.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
035-midi-cards at 824b249a0 found no open acceptance gaps.
