# 029 · Share Grain and Bass tab selection

Base b98b22a08, implementation 2c5fa6a22. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

Grain and Bass previously handled input, highlights and body visibility in two
local strips. InstrumentTabStrip now mounts the supplied pages and updates their
visibility together with the selected label. Each Build supplies its own hint.

1. InstrumentTabsChecks in --device-tabs selected Pitch on Grain and Mod on Bass
   with left clicks, checked the active tab, exclusive page visibility and visible hint, then returned to
   Grain and Signal. Neither action created an undo entry.
2. Right-clicking the same targets left the first tab active with its original
   hint. The same headless case passed on the base and combined build.
   DeviceTabsTests retains independent selection and repeated pick coverage.

Build FLOW fell from 57 to 50 for Grain and 64 to 57 for Bass. Bass fell
from 520 to 485 measured lines. Removed the SIZE exception and 32 obsolete COPY keys.

Retained the Ceiling and Auto Filter T1/T2 cases. They cover other device
layouts and history. Added the missing control checks in the same headless
route because pointer input and the rendered state are part of the contract.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50883128418) passed on Linux.

Local checks passed for 304 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (10 keys, 0 above candidate limits).
The combined 028–032 check on b98b22a08 passed 310 unit tests and the
architecture self-test, with 34 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The local arm64 base smoke run exceeded two render overload timing limits under concurrent load. No limits changed.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
029-instrument-tabs at 2c5fa6a22 found no open acceptance gaps.
