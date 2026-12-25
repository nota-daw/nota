# Data model: On-screen MIDI controller

Nothing here is saved in a project.

## Settings (per user, `Nota.Application/Settings.cs`)

| Field | Type | Default | Rule |
|---|---|---|---|
| `ControllerShown` | bool | false | Quitting does not count as hiding |
| `ControllerFloating` | bool | false | |
| `ControllerHeight` | double | 390 | At least 190; fitting never changes it |
| `ControllerWindowWidth`, `ControllerWindowHeight` | double | 980, 420 | Content at least 340 × 190, design units |
| `ControllerWindowX`, `ControllerWindowY` | int? | null | Screen pixels; off every screen → centre of the main window |
| `ControllerTab` | string | "" | Unknown or not offered → first tab |
| `ControllerMode` | string | "keys" | `keys`, `scale`, `chords`; unknown → `keys` |
| `ControllerKeyLetters` | bool | true | |
| `ControllerFollow` | bool | true | |

## ControllerFocusModel (session)

| Field | Meaning |
|---|---|
| `TrackId` | Shown track; 0 when the project has none |
| `Device` | `DeviceAddress?`; null when the track has no devices |
| `Page` | 0 … page count − 1 |
| `Follow` | From settings |

Transitions:

- **Step track / device / page**: stops at the ends. A new track lands on its instrument, else its
  first device; a new device on page 0.
- **Follow on**: takes Nota's track, device and page at once; afterwards changes go both ways.
- **Follow off**: keeps what it shows.
- **Track or device removed, project opened**: the nearest track that exists; the track rule for the
  device; the page is clamped.
- Any change of track first releases every surface note, centres the wheel and lifts sustain on the
  old track.

## NoteHolds (session)

- Key: (track, pitch). Value: the set of holders: pointer id, computer key, latched sustain excluded.
- First holder in → note-on. Last holder out → note-off. A second holder sends nothing,
  except to the armed tracks: another track may be armed by then, so there the
  note is struck again (note-off, note-on).
- `ReleaseAll()` ends every note: panel hidden, moved or resized by tab change, mode or octave
  changed, focus lost, project closed.

## TypedNotePlayer (session)

- `Octave` (−4 … 4), `Velocity` (1 … 127, starts at 100), `Changed` event.
- Held key → (destination, pitch). Destination is a track, or the armed tracks. Fixed at key-down.

## ControllerLayout (value, computed)

- **In**: width, height, picked tab, page count, whether the track has devices.
- **Out**: a rectangle for each visible part, tabs in order, the active tab, header contents, which
  strip controls fit, the glass rectangle.
- **Always true**: each part is visible or has a tab; no rectangles overlap or leave the area; the
  glass is 128 : 48 inside an equal 6 px bezel; stop, play, record, the track and the dock button
  are placed.

## Sounding notes (engine → app)

- 128 bits per track, after MIDI effects. Empty for a track with no instrument, a frozen track or an
  unknown id.
