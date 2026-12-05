# Quickstart: validating the Pattern step sequencer

1. **Automated**: on Windows run `scripts/build-win.ps1` (on macOS or Linux, `scripts/build.sh`). The smoke test runs `PatternGridTests`: step math for all eight resolutions, detection, note edits, Drum Rack and GM row building, the sidecar round trip, and the design-token checks for the new views. It must report 0 failures.
2. **Any instrument (US1)**: in a new project, add a track with Nota Volt and draw an empty 1-bar MIDI clip. Open **Pattern**: there are 8 GM rows. Rename C2 to "Bass hit", click 4 steps, and play. Volt plays them. Open the piano roll, and the notes are at C2.
3. **Plug-in track**: repeat step 2 on a track hosting a VST3 instrument (any drum plug-in). No Drum Rack is anywhere in the project.
4. **Per-row resolution (US2)**: set rows to 1/16, 1/8, 1/8T and 1/4. The headers read 16, 8, 12 and 4 steps, and the columns line up in time. Step 2 of the 1/8T row writes a note at beat 0.333.
5. **Detection**: in a new project (nothing remembered yet), draw hats every 1/8T and a snare on beats 2 and 4 in the piano roll, then open Pattern. The hats read 1/8T (12) and the snare reads 1/4 (4). Move one snare note by 1/16, use **Detect from notes** on its row, and it reads 1/16.
6. **Velocity (US3)**: Shift-drag a lit step from bottom to top. The fill follows, and the piano roll's velocity lane shows the same value. One undo reverts the whole gesture.
7. **Paint (US4)**: press on step 1 and drag to step 8. All 8 are lit, and one undo clears them.
8. **Drum Rack regression**: open a project saved by 0.62.x with a Drum Rack pattern. The same rows, colours and lit steps appear.
9. **Save and reopen**: the custom names, the added rows and the resolutions come back. Row height survives a restart.
10. **Themes**: switch through all four themes with Pattern open. Nothing stays in the old colours.
