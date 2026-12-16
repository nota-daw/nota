# 013 · Menu and palette commands

[Spec](../slices/013-commands/spec.md) · [Tasks](../slices/013-commands/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on 3196c60f

One `CommandRegistry` (CP-24) holds every command. `MainWindow.BindCommands` binds each catalog id to its handler. The main menu runs a command through `app:Commands.Id`, the keyboard through the key bindings, and the palette through `ActionPaletteProvider` with `onlyIfAvailable`. The menu and the keys run a command whatever its availability, so its handler can say in the status line why it did nothing. The palette runs only an available command.

Three places still decided which commands to offer:

- **The menu** removed View ▸ Show menu bar on a host without an in-window menu key (`MainWindow.HasMenuKey`), and View ▸ Scripts while scripting is off.
- **The palette** listed every bound command that isn't palette-hidden. The catalog hid Show menu bar from the palette by operating system (`OperatingSystem.IsMacOS()`).
- **The macOS app menu** (About, Check for updates, Settings) called the window's methods directly, outside the registry.

The [headless check](../../../tests/Nota.ModularUiTest/CommandsChecks.cs) (`--commands`) runs the main window as a host without a menu key, as on macOS. The cases were first run against this base:

| Case | Check | Base result |
|---|---|---|
| K1 | Every command in the menu is in the palette | Passed (59 menu commands) |
| K1 | A command the host withholds is offered by neither | **Failed** in the headless run, which sets `HasMenuKey` false on Windows: the menu dropped Show menu bar, but the palette offered it as available, and running it did nothing (`ToggleMenuBar` returns without a menu key) |
| K2 | Metronome, Lock envelopes, Meter track and Loop record mode flip from the menu item and back from the palette item, each through one registry run | Passed |
| K3 | A focused text field keeps select all, undo, delete and space: no clip selected, no project undo, no playback | Passed |

The K1 failure is not a defect users saw. In the app `HasMenuKey` is `!OperatingSystem.IsMacOS()`, so on a real Mac the catalog's operating-system flag hid the command from the palette too. The two rules agreed only because those two values coincide. Any host that sets `HasMenuKey` on its own, such as this check and the Appearance checks, saw them disagree. So this is a consolidation, not a fix: one rule now replaces both.

## Changes

- **One eligibility.** `PaletteCommand.IsOffered` (bound and not withheld) and `ICommandRegistry.Withhold` are now the single owner of whether a host offers a command. The catalog's operating-system flag on Show menu bar is gone:
  - The menu removes every item whose command is not offered. That covers features that are off and the withheld Show menu bar in one rule.
  - The palette lists only offered commands.
  - The keys and `Run` skip a command that is not offered.
  - Placement on macOS stays in the menu view: File ▸ Exit and File ▸ Settings move to the app menu. The palette still offers both, because they work there.
- **Refactor.** The macOS app menu's items name their command with `app:Commands.Id` and run it through the registry. Settings' key follows its id instead of matching the localized header. The effect is unchanged.
- **Kept where they are:** focus handling and the palette view (`CommandPaletteView`), and the platform menus (`MacAppMenu`, `MenuMirror`, `MenuItemsPanel`, `LocateMenu`).

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · same effect from menu and palette | K1 and K2 headless cases (the app menu's three items are clicked through a desktop lifetime whose main window is the test window); `K1_ThePaletteListsEveryOfferedCommandOnce`, `K1_AWithheldCommandIsOfferedNowhere`, `K1_WithholdingAnUnknownCommandThrows`, `K2_AnEnabledCommandRunsTheSameFromMenuAndPalette`, `K2_AnUnavailableCommandRunsFromTheMenuOnlyToExplainItself` | The menu and the palette offer the same commands. Each enabled command runs the same handler once from either path. Each app menu click runs its registered command once. |
| 2 · a focused text editor keeps its shortcuts | K3 headless case | The field's own select all (the platform's hotkey) selects its text. The app's command chords (⌘A and ⌘Z on macOS, Ctrl elsewhere) leave clips and project history alone. Delete and space stay in the field. On macOS, AppKit offers menu key equivalents to the focused view first; that path is not observable headlessly and is unchanged here. |

## SC-002 · Ownership

| Path · scope | Owner · case | Decision |
|---|---|---|
| `MainWindow.Commands.cs` · `MainWindow` | `CommandRegistry` · K2 unit cases | Retained: the handlers are the views' own methods |
| `MainWindow.MenuKeys.cs` · `MainWindow` | `PaletteCommand.IsOffered` · K1 | Retained; drops what is not offered |
| `MainWindow.MenuButton.cs` · `MainWindow` | `CommandRegistry.Withhold` · K1 | Retained; the host rule is set where the platform menu is built |
| `PaletteProviders.cs` · `ActionPaletteProvider` | `PaletteCommand.IsOffered` · `K1_AWithheldCommandIsOfferedNowhere` | Retained, filter changed |
| `MainWindow.Palette.cs` · `MainWindow` | `PaletteCommand.CanExecute` · K2 unit case | Retained |
| `Commands.cs` · `Commands`, `Commands.IdsIn` | `Commands` · K1, K2 | Retained; adds a menu id walk |
| `App.axaml.cs` · `App.OnAppCommand` | `CommandRegistry` · K2 | Extracted from three direct handlers |
| `CommandPaletteView.cs` | `CommandPaletteView` · K3 | Retained: focus stays in the palette view |
| Other providers, `PaletteToast`, `MainWindow.Menu.cs`, `MacAppMenu`, `MenuMirror`, `MenuItemsPanel`, `LocateMenu` | Their own types | Retained: views and platform menus with no eligibility decision |

- **xUnit:** 5 cases in `CommandsTests`.
- **Headless:** `--commands` runs 8 checks and is added to all three platform build scripts.
- **Architecture:** no ceiling grows. The `shell.tsv` rows for all 12 seed paths are reviewed, plus two added scopes.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~CommandsTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --commands`
