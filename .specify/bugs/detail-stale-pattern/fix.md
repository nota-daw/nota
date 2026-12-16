# Bug Fix · Stale Pattern after track selection

- **Slug** detail-stale-pattern
- **Fixed** 2026-12-14
- **Assessment** [assessment.md](assessment.md)
- **Status** applied

## Summary

Only an editor that survives the track change can suppress the replacement editor.

## Changes

`DetailHost.CaptureTrack` now combines ownership and on-screen visibility. The same flag controls both the first MIDI clip lookup and the fact sent to FollowTrack.

## Tests Added or Updated

`tests/Nota.ModularUiTest/DetailSelectionChecks.cs` enters Pattern directly from Devices, clicks the track header and checks the placeholder or replacement MIDI editor in both modes.

## Local Verification

`dotnet run --project tests/Nota.ModularUiTest -c Release -- --detail-selection` passed all 21 checks on macOS arm64.

## Deviations from Assessment

None. The separate CI change in 8fccd80ff automates the host suite.
