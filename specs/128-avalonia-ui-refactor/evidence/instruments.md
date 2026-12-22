# 034 · Register instrument editors and isolate Consort tab selection

Base c9ae7e953, implementation 40a712db9. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

At c9ae7e953 InstrumentCardFactory mixed kind lookup with the parameter guard.
Consort built the tab strip alongside page content. The typed registry now owns
eligibility and ConsortTabFrame owns page changes through DeviceTabs.

- I1 · InstrumentsChecks resolved all 19 registered kinds with and without
  parameters. Sampler, External MIDI and Custom retain their parameterless editors.
  In a mounted Consort, Seq → Patch → close restored Seq and rebuilding kept Seq,
  including the visible step grid, pitch lane and sequence mode controls.
- I2 · For −1, 3, 4 and 999 the generic Open GUI card exposed no synthetic knob.
  All parameter IDs and values on the backing instrument survived the rebuild.
  History stayed empty.

The card interface, shared controls, envelopes and individual synth, external MIDI,
rhythm and SoundFont bodies still own their device-specific controls and preset
handling. Hosted routing stays with the caller. The headless cases exercise real
editor types, selection and history in the existing runner. Consort Build flow
fell from 212 to 203 and size from 965 to 933.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/51019117159) passed on Windows.

Local checks passed for 322 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (6 keys, 0 above candidate limits).
The combined 033–037 check on develop 90cd7d9ea passed 327 unit tests and the
architecture self-test, with 37 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The arm64 base build and smoke passed with NOTA_UNIVERSAL_BINARY=OFF. The original --device-tabs and --imports routes also passed on the base. The first Linux preflight exceeded the native vocoder timing comparison (98.4 ms vs 77.9 ms for Chamber). This package touches managed instrument cards only. Timing limits are unchanged.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
034-instruments at 40a712db9 found no open acceptance gaps.
