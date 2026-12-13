# LILT v5 in Nota

Build with the provided LILT/LILT/models folder in the checkout. Local builds copy
LILT_Vibrato_v1.onnx and LILT_Expression_v2.onnx to LILT beside the executable.
Published installs require the user to put those two files there. The model kit
does not specify redistribution terms for the weights. No PTH files are needed.

1. Open a MIDI clip, select editable notes in the active clip and open Notes.
2. With LILT pitch on, choose depth in cents, rate in Hz, humanization, asymmetry,
   onset and fades in milliseconds, attack, release and drift. Velocity sets dynamics.
3. Choose a destination. A conventional solo VST uses channel 1 and ±2 semitones
   by default. Match both settings to the instrument. Leave CC at −1 for pitch bend.
   For a mapped CC, choose a continuous controller and configure the receiver to use
   64 as neutral and the chosen range at either extreme. A vibrato-depth-only CC
   cannot reproduce signed pitch. For SWAM, check the loaded preset's MIDI mapping
   before playback. No specific SWAM preset is assumed.
4. For chords, enable MPE on both ends. Match the lower zone with master 1,
   members 2–16 and the same bend range (default ±48). Additional voices beyond
   15 play without independent bend. Avoid mixing conventional routes and MPE
   on the same instrument or overlapping another clip's channel automation.
5. Click Generate or update pitch. If prompted, install the AI runtime and click again.
   Clicking the button again generates a fresh performance. Drag a pitch slider to
   preview an adjustment to the current take. Releasing the slider commits one edit.
   With several notes selected only the adjusted parameter changes on notes that
   already have LILT data. MIDI routing faders apply on release.
   Use the four retake buttons to replace a single layer. Bypass and resume work
   without installed models. Remove subtracts generated layers and keeps authored
   offsets. Generate again on the same selection whenever you want a new take.
6. With Bend active, draw over a note. Hold Alt for a straight line. Resize a generated
   note to automatically retake vibrato at the same nominal Hz and refit its release.
   Duplicate, drag-copy or paste to get a new vibrato performance. Moving a note or
   cutting and pasting it once preserves its take. Plain drawn bends still stretch.
   If the models are unavailable, the editor uses a phased oscillator at the stored
   rate and depth. Existing baked playback needs no models.
7. Save and reopen, then compare playback, Freeze and export. The project contains
   the audible pitch and does not need inference for playback.

## Regression checks

Use the absolute path of the platform ONNX Runtime 1.23.2 library for RUNTIME.

    dotnet run --project tests/Nota.SmokeTest -- --lilt LILT/LILT RUNTIME
    dotnet run --project tests/Nota.ModularUiTest -- --lilt-editor RUNTIME
    dotnet run --project tests/Nota.ModularUiTest -- --piano-roll-pitch
    dotnet run --project tests/Nota.SmokeTest -- --mpe
    dotnet run --project tests/Nota.SmokeTest -- --midi-clip-stretch
    ctest --test-dir src/native/nota.engine/build --output-on-failure

Windows x64 reference run, all errors in cents before editor point reduction.

| Take | Maximum | RMS |
| --- | ---: | ---: |
| 1 | 3.4101e-7 | 4.2483e-8 |
| 2 | 6.3570e-7 | 2.8531e-7 |
| 3 | 1.4095e-6 | 9.5881e-8 |
| 4 | 2.7065e-6 | 1.3409e-7 |
| 5 | 4.3844e-7 | 4.3625e-8 |

Five six-second takes took 129 ms including CSV reads, excluding session creation.
This measures elapsed time on one Windows machine. Hosted MIDI tests use a test instrument.

The Windows editor regression measured 6.000 Hz after shortening eight beats to four
and after extending four to six at 120 BPM. It also checks drag resize, Ctrl-drag,
duplicate, paste, manual vibrato, unchanged source notes and independent seeds.
