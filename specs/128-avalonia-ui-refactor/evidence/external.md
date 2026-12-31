# Edits from outside the window · 053

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/053-external/spec.md) · [Plan](../slices/053-external/plan.md) · [Tasks](../slices/053-external/tasks.md)

An edit by an MCP client, the Assistant, a script or a phone refreshes each shown view once. A service that
is off, or a window that has closed, gets no callback.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which views an outside edit refreshes, and when | OutsideEdits (new) | ExternalTests, ExternalRefreshChecks |
| Which clip is which once an outside edit shifted the indices | ClipFollow (new), OutsideClipMoves (new) | ClipFollowTests, ExternalRefreshChecks |
| Where the clips are after an undo or redo of several shifts made in one step | ClipMoveHistory (new, from MainWindow) | ClipMoveHistoryTests, ExternalRefreshChecks |
| When Remote has news, and whether it follows the network | RemoteService | ExternalRefreshChecks |
| User tools in the palette and Shortcuts, while the window listens | UserToolCommands (from MainWindow.Scripts), through IUserToolCommandSource | ExternalRefreshChecks |
| What the window attaches to services | WindowBindings | WindowBindingChecks, ExternalRefreshChecks |

## Cases

1. **One refresh for each shown view.** A real main window counts rebuilds after a tool's and a phone's edit in
   Arrangement, Session and Modular, and with the Mixer open.
2. **Off or closed.** Both services off at the start, a network change with Remote off, news queued while the
   window closes, news after that, and a network change after shutdown.
3. **Editors stay with their clip.** A tool removes a clip before the open one, removes the open one, does it
   while a tool preview is open and in a folded group, and clears a Session slot with notes or audio.

## Defects

13 of 23 checks failed on the base.

- A tool's notes did not appear in the open clip, and a clip that a tool removed kept its editor.
- A tool's device did not appear in Modular. The master volume showed the old value.
- A phone's edit rebuilt the Mixer, which already follows the engine, and the Session while hidden.
- Remote reported a change at a start with Remote off, and on network changes with it off or shut down.
- After the window closed, queued news still refreshed it, the script clock ran on, and the user tool registry
  still held the window.

Seven more checks came from review and failed before their fix. An open editor went on to the next clip when a
tool removed one before it, and an open preview was then written into that clip. A cleared Session slot kept its
editor, and each outside edit dropped the notes picked in a slot. Clips have no lasting id, so one is recognised by
its place and content. An editor whose clip cannot be recognised closes.

A tool's preview in the piano roll plays from the engine. The editor is left alone while one is open, so
an outside edit does not keep the preview unasked. The note that arrived shows after the next reload.

## Kept as it is

- The Assistant refreshes after each call and once more when its undo step closes.
- A device panel whose track was removed by a tool becomes empty.

## Timing

Not measured. A refresh runs per edit, not per frame, and a phone's edit now does less.
