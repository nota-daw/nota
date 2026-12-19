# Verification
Insert Fossil, play a chord, open Sources, select project clips and solo each by disabling the other three. Compare S and L controls. Save, reopen and compare playback. Run native Fossil tests and scripts/build.sh.

## Reproducible checks

- Build the Release solution and native engine with `scripts/build.sh`.
- Run `src/native/nota.engine/build/catch2_test_devices "Fossil*"` on macOS.
- Run `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --fossil` for recording capture, deletion, preset and project recall.
- Run `dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --device-tabs /tmp/nota-fossil-shots` for actual S, L and tab captures.
- Run `dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --changed origin/develop`. The shared rack list reduces the RackCardView ceiling from 3494 to 3478.

## Observed on macOS

The universal Release build passed scripts/build.sh, including 62 native cases, 261 managed unit tests, headless cards, the complete smoke suite and scanner checks. The changed desktop architecture check reported zero limits exceeded. The separate manual build and link checks completed without errors.
