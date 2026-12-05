# Verification of Piano Roll drags during recording

- Date 2026-12-02
- Result verified
- [Fix](fix.md)

`dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-recording-drags` passed all four combinations of Arrangement or Session and velocity or stretch. Each case committed the preview and retained the recorded note before it. The Windows native and managed builds and the MIDI trim and expansion smoke checks passed.
