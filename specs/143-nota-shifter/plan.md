# Implementation plan · Nota Shifter

[Spec](spec.md) · [#1376](https://github.com/nota-daw/nota/issues/1376) · develop

## Summary and technical context

Add audio effect 30 in the C++20 devices registry. Allocate stereo history at
sample-rate setup, smooth edits, read the transport for sync, clamp feedback
and track silence. Share the quadrature filter and use the existing delay,
envelope and stereo preview primitives. Include pitch wheel data in prepared
MIDI key scratch. Test tone spectra, timing, MIDI and duplicate state.

Use .NET 10 catalog entries, generic persistence and DeviceEditTarget through
EffectCardEditing. Build a themed Avalonia card with LFO and MIDI tabs.
Supply preset examples, controller pages and English strings.

## Constitution check

Issue verified. No dependency, new C ABI calls, plugin code or graph mutation.
No allocation, I/O or lock in processing. Existing parameter, routing and
transport mechanisms meet AR-4 through AR-9. Check strict builds, formatting,
smoke, managed boundaries and documentation before submission.

## Project structure

Native files live in src/native/nota.engine/modules/{devices,dsp,engine}.
Managed registration and panels live in src/managed. Add integration coverage
in tests/Nota.SmokeTest. See [decisions](research.md), [state](data-model.md),
[panel](contracts/panel.md) and [validation](quickstart.md).

## Panel refinement

Reuse the device refresh path, size switch, knob cells, modulation marks and
theme type scale. Keep one binding per parameter in both layouts. Block pointer
and typed edits for dormant controls, including Duty on the graph. Exercise the
real cards in the headless device tab suite. Refresh documentation and captures.
