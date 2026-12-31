# Small windows and menus · 062

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/062-dialogs/spec.md) · [Plan](../slices/062-dialogs/plan.md) · [Tasks](../slices/062-dialogs/tasks.md)

A small window or a menu does what was picked once, gives the keyboard back, and leaves nothing behind.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| How long a progress window is up, and what stops its work | ProgressWindow.Over and CancelWork (two copies before) | `--dialogs` |
| Which cell of a menu row a click or Return picks | MenuKit.PickRow | `--dialogs` |
| A window's title bar and where its title stands | NotaWindow, TitleCenterPanel | `--dialogs` |
| The Cut / Copy / Paste menu of a text box | TextBoxMenu | `--dialogs` |

## Cases

1. **Keyboard and pointer activation execute the same action once.** ConfirmWindow and TextPromptWindow answer once to
   each button, to Return and Esc in the field, and to the close button. A menu item, a switch, a key of a row and a
   colour are each picked once, by a click and, for the rows and an item, by the arrows and Return.
2. **Dismissing a window restores focus and leaves no handler attached.** After every answer the field under the window
   has the keyboard again and has heard no key. A closed ConfirmWindow, TextPromptWindow and ProgressWindow is collected.

## Defects

Each failed on the base.

- The close button of a progress window took the window away while its work ran on, so the project could be edited under
  an export. It now does what Cancel does, where there is one, and the window stays until the work has stopped.
- A pointer that went straight onto a key of a menu row (a track's height or colour, for one) picked the key that was chosen
  before: the menu selects the row after the pointer has entered the key, and that moved the cursor back.
- A click on the caption of such a row picked the key the pointer had passed last. A pointer that
  came straight onto the caption picked the chosen one, or the first where none was (found in review). It picks nothing now.

## Read, and left as it is

- Buttons take no keyboard focus, on purpose, so the transport keys always reach the window (`NotaTheme.axaml`).
  ConfirmWindow therefore answers to the pointer only, as before.
- Whether the platform's own menu bar shows the same items is outside the headless route.
- There is no pure decision here, so there is no `DialogsTests.cs`.
