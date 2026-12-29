# Shared controls · 063

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/063-primitives/spec.md) · [Plan](../slices/063-primitives/plan.md) · [Tasks](../slices/063-primitives/tasks.md)

A shared control takes one pick for one press, and keeps it when the theme or the language changes.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether a switch is on, and who is told | ToggleSwitch | `--primitives` |
| The key and mode that are picked | KeyPicker | `--primitives` |
| A drag in the colour picker, its end and Esc | ValueGrab (a copy in ColourPicker before) | `--primitives` |
| The accent the Custom popover keeps when it closes | AccentPopover (taken out of PreferencesWindow), AccentPreview | `--primitives`, DisplayTests |
| Swapping a whole list with one notification | BulkObservableCollection | PrimitivesTests |
| A text in XAML: the language, then English, then the key | Loc, through TExtension | `--primitives` |

## Cases

1. **Keyboard and pointer activation update the current choice exactly once.** One press on a switch, its label, a key,
   Major or Minor, a colour and a search field is one change; setting a switch from code is none. Switches and buttons
   take no keyboard focus, on purpose, so the transport keys always reach the window. The keyboard's part of the case is
   the search field and the menu rows of `--dialogs`.
2. **A theme or locale change does not reset the choice.** The switch, the key, the colour and the search text go through
   all four themes unchanged. Nota reads its language at start-up, so a switch that is open meanwhile is not touched.
   A sleeping section wakes in another theme looking like one built there.

## Defects

Five checks failed on the base.

- Esc did nothing during a drag in the colour picker, and a drag whose pointer was taken away went on with the next
  move, in the area and in the hue strip.
- `BulkObservableCollection.ReplaceAll` cleared the list before it read the new items. A list could not be swapped for a
  part of itself, and one whose source failed was left empty with nobody told. No caller does either today.

Two more came from the review. Esc on a drag in the Custom popover took the picker's own colour for a pick: with a
preset worn and an earlier custom colour remembered, closing the popover then saved that colour. It now goes back to
what was accepted before the drag. Two checks failed on the code before.

## Read, and left as it is

- PluginPreviewBackdrop with a picture needs a plug-in whose window was open; the route covers the plain section.
- NaBadge draws both kinds the same. It is the look that was agreed, on the one control that uses it.
- AudioMath, the clock, the toolbar's side, TrackNames, NaBadge and TExtension each got a short check.
