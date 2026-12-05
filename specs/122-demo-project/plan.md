# Implementation Plan: Demo project

**Branch**: `feat/demo-project` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/122-demo-project/spec.md`

## Summary

Add a demo song, "Night Drive", that the app builds on a reset engine the way
`ProjectTemplate` builds a new project: a Drum Rack with the Linnwood factory kit, Nota Volt
(bass, lead), Nota Keys and Nota Pentad with factory presets, the template's Reverb and Delay
returns, 33 bars of clips in four sections, four Session scenes, a Rhythm group, sends and a
Volume lane. The start window offers it while the recent list is empty; **Help → Open demo
project** and the palette open it any time. It opens untitled, named after the song, with no
undo history. No engine or ABI change.

## Technical Context

**Language/Version**: C# / .NET 10, Avalonia (managed app only)
**Primary Dependencies**: none new
**Storage**: none (no project-file change; the demo is not a file)
**Testing**: `tests/Nota.SmokeTest` — `DemoProjectTests` (`--demo`, also in the full run)
**Target Platform**: macOS, Windows, Linux
**Project Type**: desktop app (engine untouched)
**Performance Goals**: building the song < 0.5 s, including the first render of its kit (measured 0.25–0.33 s)
**Constraints**: audio-thread rules untouched; project content is never localized
**Scale/Scope**: 1 new infrastructure file, ~6 app files, 1 test file

## Constitution Check

- No new dependency; AGPL headers on the new files. ✅
- No audio-thread code touched; the demo uses existing engine calls only. ✅
- The builder lives in `Nota.Infrastructure` next to `ProjectTemplate`, so the smoke test drives
  it without a window. ✅
- Interface text through `Loc` (keys in `en.json`); song names are content and stay literal, as
  `ProjectTemplate`'s "Reverb" / "Delay" do. ✅
- No binary assets: the kit is synthesized by `DrumKitService`, the presets are factory presets. ✅

## Design

1. **`Nota.Infrastructure/Persistence/DemoProject.cs`** (new): `Apply(engine, presets, kits)`
   sets 124 BPM and 4/4, creates the tracks (`IDrumKits.CreateTrack("linnwood")` after rendering
   the kit, so samples that can't be written leave the drums out rather than an empty rack;
   `AddVoltSynthTrack` / `AddKeysTrack` / `AddPentadTrack` + `IFactoryPresets.ApplyInPlace` and
   `SetDevicePresetTag`, so the card names the preset), adds the returns through
   `ProjectTemplate.AddReturns` (factored out of `ApplyDefault`), writes the clips and their
   notes (Am–F–C–G; the hook keeps to A minor), sets levels and sends, a pad Volume lane fading
   in over four bars, groups Drums + Bass as "Rhythm", sets the sections and builds four scenes
   of four-bar loops. Ends like the template: `SetPanLaw(Stereo, checkpoint: false)` and
   `ClearUndoHistory()`. Returns "" or the first warning; the rest is built regardless.
   `Name`, `Bpm`, `KeyCode` (A minor) are public for the app.
2. **`MainWindow.Files.cs`**: File → New's reset (engine, transport, links, MIDI-learn, pages,
   track view) becomes `StartUntitledProject(name, bpm, keyCode)`, and its tail
   `ShowStartedProject()`. `DoOpenDemoAsync` = save prompt → `StartUntitledProject(DemoProject.Name,
   124, Am)` → `DemoProject.Apply` → `ShowStartedProject` → status line. A new `_untitledName`
   gives the window title and the save dialog's suggested name; opening or saving a project clears it.
3. **Command `help.demo`** in `CommandCatalog` (palette, keywords "example song sample tutorial
   learn"), bound in `MainWindow.Commands.cs`, and a Help menu item in `MainWindow.axaml` after
   Documentation.
4. **Start window**: `WelcomeWindow` takes an optional `onOpenDemo`; when given, a plain button
   **Open demo project** follows **Open…** in the actions row. `MainWindow.Welcome` passes it only
   when the recent list is empty. Not a call to action in the empty recent list (DESIGN.md: an
   empty state is one line).
5. **Strings**: `common.open_demo_project` (menu, palette, start window), `welcome.demo_project_tip`,
   `main.files.opened_demo`, `main.files.opened_demo_with_warning`. The palette keywords are
   listed as data in `LocalizationAllowList.txt`.
6. **Docs**: CHANGELOG [Unreleased] Added; FEATURES.md (nota-features).

## Project Structure

### Documentation (this feature)

```text
specs/122-demo-project/
├── spec.md
├── plan.md
├── tasks.md
└── checklists/requirements.md
```

### Source Code (repository root)

```text
src/managed/Nota.Infrastructure/Persistence/DemoProject.cs       (new)
src/managed/Nota.Infrastructure/Persistence/ProjectTemplate.cs   (AddReturns)
src/managed/Nota.App/MainWindow.Files.cs                         (open demo, untitled name)
src/managed/Nota.App/MainWindow.Commands.cs                      (binding)
src/managed/Nota.App/MainWindow.axaml                            (Help menu)
src/managed/Nota.App/MainWindow.Welcome.cs                       (offer on first launch)
src/managed/Nota.App/WelcomeWindow.cs                            (button)
src/managed/Nota.Application/Palette/CommandCatalog.cs           (help.demo)
src/managed/Nota.Application/Localization/en.json                (strings)
tests/Nota.SmokeTest/DemoProjectTests.cs                         (new) + Program.cs
tests/Nota.SmokeTest/LocalizationAllowList.txt                   (palette keywords)
```

## Complexity Tracking

None.
