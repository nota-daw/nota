# 028 · Share Valve and Vintage switch bindings

Base b98b22a08, implementation 4be7824dc. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

Both bodies used local copies of Toggle, Seg and Chips. DeviceCardFactory maps
kinds 6 and 8 to these bodies. The callbacks still close over one build and its
parameter indices. DeviceCardKit renders the choices and registers each readout.
The bodies retain their distinct gate, cabinet and wear controls.

1. ChipsChecks in --device-tabs clicked each switch and observed a single write,
   a single refresh and the new SwitchTrack state. A temporary real-card replay
   opened Cab on Valve and Character on Vintage, twice each. On the base and
   combined build, parameter 8 and 14 respectively changed with the indicator.
   A chip click then wrote zero and a segment click wrote half scale. Each
   refreshed once, highlighted only the chosen cell and kept its Learn index.
2. ChipsChecks recorded Learn registrations on both builds. Switch and chip
   retained index 4 or 7 as supplied. The view-only chip registered nothing.
   This checks Learn routing without a physical controller.

Build FLOW fell from 78 to 68 for Valve and 101 to 91 for Vintage. Removed
50 obsolete COPY keys. The remaining shared lines belong to other controls.

Retained the Ceiling and Auto Filter T1/T2 cases. They cover other device
layouts and history. Added the missing control checks in the same headless
route because pointer input and the rendered state are part of the contract.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50883076504) passed on macOS.

Local checks passed for 304 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (13 keys, 0 above candidate limits).
The combined 028–032 check on b98b22a08 passed 310 unit tests and the
architecture self-test, with 34 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The local arm64 base smoke run exceeded two render overload timing limits under concurrent load. No limits changed. The initial Linux job failed two I2 shutdown checks in --imports. Both passed locally on the base and all five branches. Import code is unchanged.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
028-chips at 4be7824dc found no open acceptance gaps.
