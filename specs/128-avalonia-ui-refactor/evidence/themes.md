# Themes · 060

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/060-themes/spec.md) · [Plan](../slices/060-themes/plan.md) · [Tasks](../slices/060-themes/tasks.md)

A window that is open while the theme changes looks like one that is built in the new theme.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which theme is worn, also while its file is missing | AppearanceChoice.Worn (taken out of NotaThemeService) | ThemesTests |
| What a theme is worn with: corners, values typeface, shadows, Fluent's accent ramp | ThemeOutfit (new) | `--themes` |
| Putting it on the running app | NotaThemeService | `--themes` |
| Bringing a page up to date that was in no window at the time | NotaAway (new) | `--themes` |

## Cases

1. **All four themes keep the same geometry and controls.** Each instrument, audio effect and MIDI effect card, the
   two instrument racks, and the three views of the main window are open while the theme goes through all four. The type
   and the bounds of everything on show stay the same.
2. **Switching back restores colors without stale brushes.** In each theme the open card or window is compared,
   pixel by pixel, with one built in that theme. Back in the first theme it is compared with its first picture.

A graph that moves by itself is left out of the pictures: the check first watches the card for half a second and
blanks what changed. That is one graph each on Compressor, AutoGain, Vintage, and two MIDI effects.

## Defect

Brushes are shared and change in place, so they reached every page. Corners, typefaces and text sizes are laid over
each control, and only the controls in an open window were given new ones. A page away from its window at the time,
such as another tab of a device card, came back with the corners, typefaces and sizes it had left with. Three of the
route's checks fail on the base for this. The interface font, which came to develop later, had the same gap and is
covered too: `NotaSkin.Reapply` itself now tells `NotaAway`, so no caller has to.

## Read, and left as it is

- The bitmaps that some graphs keep, and the brushes built once, follow the theme: the pictures of case 2 match.
- NotaNum, NotaText, NotaUiScale and the size and spacing constants hold nothing that depends on the theme.
- NotaTheme.axaml needed no change. Its keys are the ones the slots are published under.
- The four built-in themes are checked in the new look. The classic look is checked on a page, not on every card.
