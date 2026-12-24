# Validation

1. Run `scripts/build.sh`, then `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --shifter`.
   Inspect tone, timing and recall checks against the [spec](spec.md).
2. Run `dotnet run --project src/managed/Nota.App`. Insert Nota Shifter from
   Modulation. Try each preset with a sustained source and watch both traces.
3. Set a synced quarter echo, vary BPM and listen for progressively shifted
   repeats. Dry/Wet at 0% must leave the source intact.
4. Open the MIDI tab, select an instrument, play from C4 to C5 with Glide and bend
   at 12 st. Save and reopen. Check source, mode, mix and timbre.
5. Run `dotnet run --project tests/Nota.ModularUiTest -c Release -- --device-tabs`.
   Confirm all four themes follow mode and MIDI changes in S and L, highlight
   tuning for either modulation source and leave Duty unchanged on Random S&H.
