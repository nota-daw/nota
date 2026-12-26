# Keys and held input · 051

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/051-keys/spec.md) · [Plan](../slices/051-keys/plan.md) · [Tasks](../slices/051-keys/tasks.md)

A key goes to the text field that has the keyboard, or to one command or note. What it holds ends once.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether the key belongs to a text field | Keys.TakesText | HeldInputChecks |
| Which keys are down, and when that is forgotten | HeldKeys (new) | HeldInputChecks |
| Which window sends its keys to the main window | MainWindow.TakeKeysFrom | HeldInputChecks |
| Which command a key runs | Keys, MainWindow.Input | CommandsChecks, HeldInputChecks |
| Which note a typed key holds | TypedNotePlayer, NoteHolds | KeysTests, TypedNotePlayerTests |
| Which note a key over a plug-in's window holds | EditorKeys (was part of MainWindow) | HeldInputChecks, Milestone0602Tests |
| Which clip a launch key holds | SessionLaunches, HeldLaunches | HeldInputChecks, SessionTests |
| Which note a gamepad button holds | MainWindow.Gamepad | HeldInputChecks |
| Which tracks are armed | TrackArm | GroupLinkTests, SessionInputTests |

HeldInputChecks (`--held-input`) is a new route in the three build scripts. It types into the real main
window and a floating one, and reads the notes that sound in the engine. The headless platform does not
move activation between windows, so the test raises the platform's own signals.

## Cases

1. **Text.** A text box, a number box and the Scripts editor's text area, each in the main window and in a
   floating one, keep A, G, J, M and Space while G and J are bound to commands.
2. **Leaving.** With two notes, a Gate clip, a plug-in window's key or a gamepad button held, going to
   another app ends each once. A late release does nothing and the first press afterwards counts. Going to
   another Nota window ends the note, and the key's auto-repeat there is not a new press.

## Defects

16 of the first 35 cases failed on the base. Two more cover a window that closes in the background, which must
end nothing; found in review of the fix.

- Typed notes and a clip held on the launch key played on after the window lost the keyboard, and the
  next press of that key was taken for an auto-repeat. With the on-screen controller shown the notes ended,
  but the next press was still lost.
- A gamepad note ended only when the main window lost the keyboard, not a floating one, and not when the
  gamepad was switched off.
- A key held over a plug-in's window kept its note when the user came back to Nota before letting go.
- Undo, Redo and the grid commands took their keys from text fields in floating windows. The command
  palette's key was taken from the Scripts editor.

- Found in review: a key pressed over a plug-in's window and not read yet when the user came back started its
  note afterwards, with nothing to end it.

## Kept as it is

- The palette's and the Assistant's chords work from a text field, because a chord types nothing.
- A key held over a plug-in's window plays on when the user goes from there to another app: the plug-in's
  window does not report that it lost the keyboard. It ends on coming back to Nota.
- A gamepad and the typing keyboard on one pitch are not counted together, so the first to let go ends it.
- Play/Stop repeats while its key is held down.

## Timing

Not measured. The change runs on key presses and on activation, not per frame.
