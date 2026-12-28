# Skin pictures · 061

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/061-skins/spec.md) · [Plan](../slices/061-skins/plan.md) · [Tasks](../slices/061-skins/tasks.md)

The pictures of a skin that `preview_theme` sends show that skin, change nothing the user chose, and leave nothing behind.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Wearing a skin for a picture and going back | NotaThemeService.RenderScoped | `--skins` |
| The windows a picture is drawn in, from opening to closing | SkinPreviewRenderer | `--skins` |
| When the arrangement hears of the shared grids | EditorGrids.WhileShown (new) | `--skins` |
| The account and pull requests of the community registry | GitHubThemeRegistry | `--skins` |

## Cases

1. **A preview renders the selected skin without saving changes.** Seven parts are drawn in two skins and two looks.
   The settings are not written, no theme change is announced, the choices are the same, and a window that is open
   meanwhile keeps its typefaces, corner and colour. Another skin gives another picture, the same skin the same one.
2. **Closing preview releases resources and leaves saved choices intact.** After each part's picture its window and view
   are collected, and as many listen to the sample engine and the shared grids as before.

The three pictures of the live window (`overview`, `top-bar`, `browser`) need the whole app and are not in the route.

## Defects

Four checks of `--skins` failed on the base.

- Each picture of the arrangement or of the track menu left an arrangement in memory for as long as the app ran: it
  listened to the shared grids and to the sample engine, and never stopped.
- A part that failed while its window was being filled left that window open, off screen and transparent.

Also corrected here, from the review: Esc in an Arp Groove lane (058) put all 16 steps back, so it overwrote one that a
controller had moved meanwhile. It puts back the steps the drag moved. Its undo step covers the same ones: it counted the controller's step too, so
a drag that was taken back still left an undo step and cleared Redo. It also goes back to what a controller set on a step before the drag came to it. `--midi-views` checks all of it, and that a drag over the whole lane costs a full history one old step, not sixteen.

## Read, and left as it is

- GitHubThemeRegistry shows nothing and writes no settings. The Preferences page does both, so it was not changed.
- The sample scene is built once and stays, with its engine never started.
- The window shown last is held until the next one opens, whichever it is. It does not add up.
- Without a pure decision in the package there is no `SkinsTests.cs`. NotaSkin is covered by `--themes`, the splash art
  by SplashChecks and the smoke run.
