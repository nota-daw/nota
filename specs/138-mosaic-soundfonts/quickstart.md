# Quickstart: validating SoundFonts in Nota Mosaic

## Prerequisites

- A Release build of the engine and the solution (`scripts/build-win.ps1` or siblings).
- Test files: the generated ones in `tests/Nota.SmokeTest/SoundFont/Sf2TestFiles.cs`
  (single preset, multi-preset, stereo-linked, broken, SF3) and, for listening, any GM bank.

## Automated

| Scenario | Command | Expect |
|---|---|---|
| SF2 sample reading, `sf2=` refs, shared cache, preset switch keeps notes | `ctest -R mosaic` in `src/native/nota.engine/build` | all pass |
| Importer mapping, report, envelope choice, relink rewrite | `dotnet test tests/Nota.UnitTests` | all pass |
| Browser Files-tab row → Mosaic plays, sample-folder source, preset switch, save / reload, rack chain, relink, ten tracks share memory | `dotnet run --project tests/Nota.SmokeTest -c Release -- --soundfont` | PASSED |
| No kind 21 anywhere | `--soundfont` checks the device list and MCP | PASSED |
| Inventory and architecture | `scripts/build-win.ps1` (runs the architecture check) | green |

## By hand

1. Browser → Files → Add folder…: add a folder holding a GM `.sf2` and an `.sfz`. Both
   appear in the Files tree, and at the top of the instruments list.
2. Drag the `.sf2` row from the Files tree to a new track: a Nota Mosaic track opens, source
   tag "SF2", preset `000:000 …`. Play: piano across the keyboard. Selecting the row auditions
   that preset in the Preview Player.
3. Drag a `.sf2` from File Explorer onto an open Mosaic card: the card loads its first preset.
4. Pick `000:048 Strings` in the preset picker while holding a chord: the chord rings out
   on the piano; new notes are strings.
5. Save, move the `.sf2` to another Browser sample folder, reopen: it plays the strings.
6. Rename the file outside every Browser sample folder, reopen: the banner offers Locate….
7. Drag the row into an Instrument Rack chain: the chain is a Mosaic with the file.
8. Check Preferences → Plug-ins and the browser: no SoundFont folders preference and no
   standalone "SoundFont" instrument.
