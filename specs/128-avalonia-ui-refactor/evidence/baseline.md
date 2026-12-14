# Managed runner baseline · #1247 · 001

The production base is develop `8a27b5f50aca8cc6d115f61a18551f995d2b9ef1` with the specification-only commit `605550f1055311c25bfd6622fa33feee96010275`. The immutable path snapshot predates the scripting merge. Reconcile against the production base, not the old snapshot alone.

## Environment and workload

- macOS 26.6.2 arm64, .NET SDK 10.0.100, Release. Host architecture build with `NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh`. Scratch NOTA_DATA_DIR per process.
- Smoke uses its generated Session project (two instrument tracks, follow actions and slot properties, 120 BPM), saves a temporary .nota bundle and loads it into a second engine. No personal project or desktop preferences are used.
- Focused UI checks use the existing headless harness with its own viewport and fresh profile defaults. Physical monitor scale, hardware audio and gesture performance are outside this tooling package.
- Build native artifacts before --localization. The smoke executable reads the native engine version at startup. Build tests/Nota.ModularUiTest separately on this base before using --no-build.

## Checks before changing the solution

Release build, native CTest (59/59), scanner self-test and all six individual commands in the verification guide passed after building their prerequisites. Observed passing assertions by switch:

| Switch | Count |
|---|---:|
| --localization | 458 |
| --arrangement-clip-copy | 39 |
| --piano-roll-follow | 14 |
| --piano-roll-recording-drags | 4 |
| --piano-roll-viewport | 54 |
| --controller-redraw | 26 |

The baseline platform script exited 0. Full smoke, scan scale, default scan paths and upgrade checks passed.
