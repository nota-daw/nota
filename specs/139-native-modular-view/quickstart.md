# Verification — Native Modular View logic

1. Build the native engine and managed solution with `scripts/build.sh`.
2. Run `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --global-routing`.
   Confirm checked Math/Scope edits, invalid ports, missing sources, stale endpoints,
   no-op history and undo/redo. Confirm the shared CV topology and parameter ports,
   including Master and device reordering.
3. Run `dotnet run --project tests/Nota.ModularUiTest -c Release --no-build` for
   Track and Global gestures, device and parameter pickers and hidden polling.
4. Run `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --scope`
   for live and held trace equivalence, tempo-dependent windows, triggering,
   short-buffer reads and older project defaults. The modular UI suite checks
   that a hidden or detached Scope skips polling.
5. Run the engine boundary check, native strict build and header checks, desktop
   architecture gate, and performance gate before integrating the corresponding change.
6. Run `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --synth-lfo-sync`
   for Aurora, Sampler and Twin LFO previews. Cover Sample & Hold, Twin part and
   side selection, the Sampler playhead, rack binding and render parity.
7. The Global routing smoke round-trips a v37 bundle with remapped Math and Scope inputs,
   cross-track CV and a Master rack child. It compares export and variable-size playback
   renders from the original and reopened projects. The isolated plug-in load smoke covers
   a saved CV route whose hosted target still has no parameters at restore time.
8. Run `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --lfo-export`
   for Auto Filter and Orbit's Sample & Hold previews, stereo effect curves,
   Chorus voices, Keys and Twin Mod FX. The test compares renders with and without
   preview reads and checks Auto Filter smoothing and nested addresses.
