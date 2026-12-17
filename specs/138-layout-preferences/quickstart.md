# Quickstart: validating the Layout page

## Automated

```powershell
dotnet test tests/Nota.UnitTests --filter "FullyQualifiedName~Preferences"
```

```powershell
dotnet run --project tests/Nota.ArchitectureTests
```

```powershell
bash scripts/build.sh
```

Expect: `LayoutTests` (view model write-once, attach/detach, normalisation, schematic invariants
from [data-model.md](data-model.md)) and the trimmed `AppearanceTests` pass; architecture
inventory clean; the build's smoke test passes.

## Manual (run the app)

1. Fresh settings: Preferences → General → **Layout** shows Bottom, Left, Left selected and the
   preview matches the window (U1–U3).
2. Open a MIDI clip and dock the Mixer. Pick **Center**: the browser runs full height, Mixer +
   Detail sit under the arrangement; the clip editor keeps its scroll and selection (U4, U9).
3. Drag the Detail edge, switch back to **Bottom**, then to **Center**: the height is kept.
4. Maximise the Detail panel in Center: it fills the body, browser hidden; restore returns to
   Center. Pop the Detail out and back in: Center is kept.
5. Fold the browser to its rail in Center: the main view, Mixer and Detail widen together.
6. Toggle track headers from the View menu with Layout open: cards and preview follow (U5).
7. Pick Clip editor panel **Right** with a clip editor open: the panel moves (U6).
8. Appearance has no Track headers row; Editing has no Clip editor section (U8).
9. Restart: all three choices persist. Hand-edit the settings file to
   `"DetailPanelPlacement": 7` → opens as Bottom.
10. Repeat 1–2 in Studio Dark, Studio Light, Ember Graphite, Ember Paper; keyboard-only: Tab into
    each section, arrows move the selection.
11. Shrink the window to its minimum in Center with Mixer + Detail open: the main view keeps its
    minimum height; nothing overlaps.
