# Quickstart: check spec 151

## Automatic

```powershell
scripts/build-win.ps1
```

It builds everything and runs the unit tests, the UI tests and the smoke test. The parts for this
feature:

| Check | Covers |
|---|---|
| Unit: `ControllerLayout` sweep, 340 × 190 to 1400 × 760, every tab and kind of track | FR-020 – FR-025, SC-003 |
| Unit: `NoteHolds`, `TypedNotePlayer`, `ControllerFocusModel`, `KeyChords`, `BottomPanelFit` | FR-005 – FR-007, FR-010, FR-013, FR-017, FR-018 |
| Unit: 200 random actions with notes held, fixed seed | SC-004 |
| Smoke: `nota_track_sounding_notes` | FR-009, [contract](contracts/engine-sounding-notes.md) |
| Smoke: a take with bend, modulation and sustain | FR-012, SC-008 |
| Smoke: the controller's and Remote's frames for every built-in page | FR-014, SC-005 |
| UI: `Nota.ModularUiTest -- --onscreen-controller` | Docking, window, tabs, pointers, no clipping |

## By hand

1. New project, one Volt track. Click **Controller** in the toolbar. Click a key: it sounds (SC-001).
2. Type A W S, then Z and X. The same keys light, and the letters move with the octave.
3. Arm another track. Type a note: it sounds on the controller's track. Close the controller and type
   again: it sounds on the armed track.
4. Hold a computer key and close the controller. Release: nothing keeps sounding.
5. Play a clip: its notes light in the track's colour.
6. Add Reverb. Step to it, turn each knob, compare with the card. Undo once per drag.
7. Open Macros in Nota Remote on the same page. The two displays match.
8. Drag the panel's edge from full height to its minimum, then the window from wide to 340. Compare
   with [`mockup.html`](mockup.html) at the same sizes; no black bars at any size.
9. Move it to a window and back, quit, start Nota: same place, size and tab.
10. Open the Mixer, a clip and the controller together in a 768 px high window. Everything stays
    inside the window.
11. Drum rack: pads show the names. Audio track: "This track has no instrument to play".
12. Look at each built-in theme.
13. On a touch screen: a three-finger chord, and a slide across keys.

## Performance

Play a heavy project for a minute with the controller hidden, then shown on a moving display.
Dropouts must not differ, and the hidden run must match a build without the feature.
