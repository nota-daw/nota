# The shared library · specs/157

[Specification](../../157-nota-ui/spec.md) · [Plan](../../157-nota-ui/plan.md) · [Tasks](../../157-nota-ui/tasks.md)

The theme layer and the first controls move from Nota.App to Nota.UI. Nota looks and behaves as it did.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which theme, accent and look Nota wears | NotaThemeService (App), over ThemeWear | `--themes`, `--appearance` |
| Putting colours, shadows and shapes on an app | ThemeWear, ThemeOutfit | `--themes`, `--skins` |
| A theme for an app that is not Nota | NotaTheme | Nota.UI.Showcase.Tests |
| The user's theme folder and the classic palettes | UserThemes, ClassicThemes (App) | `--themes`, `--skins` |
| The automation dot on a library control | ControlMark, given by App | `--value-controls` |
| The words of a problem in a theme file | UiText, given Nota's language by App | smoke test, § localization |

## Cases

1. **Nothing changes on screen.** `--skins --shots`, `--device-tabs`, `--value-controls`, `--meters` and `--device-patch`
   draw the same pictures before and after, pixel for pixel. The `--onscreen-controller` pictures differ between two runs of
   the same build, so they are compared by eye.
2. **The library knows nothing of Nota.** The dependency rules refuse any Nota project in Nota.UI except Nota.UI.Core.
3. **A value set by a template is kept.** The controls' constructors set only what differs from the default.

## Architecture findings to review

`--changed` reports code that moved with a new full name. The names are the only difference, but a rename in
`Baseline.json` needs a reviewer, so none is recorded yet:

| Before | After |
|---|---|
| `MainWindow.RemoteThemeOf(Nota.App.NotaColourTheme)`, DEP 3 | `MainWindow.RemoteThemeOf(Nota.UI.NotaColourTheme)`, DEP 3 |
| `NotaThemes.ThemesFolder`, DEP 1 + 1 | `UserThemes.Folder`, DEP 1 + 1 |
| `Nota.App.Glyph.Draw`, FLOW 54 | `Nota.UI.Glyph.Draw`, FLOW 54 |

It also reports two findings that develop already has, in files this change touches: the size of `DeviceChainView`
(the change keeps its line count) and `App.Services` in `PreferencesWindow.FontPicker`.

## Defects

One, found by the pictures and fixed before review: the carets of the menu's submenu rows turned into dots, because the new
Glyph constructor set a local value that hid the template's.
