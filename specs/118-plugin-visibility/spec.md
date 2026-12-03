<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Plug-in visibility and format priority

- **Feature branch** `feat/plugin-visibility`
- **Created** 2026-11-30
- **Status** Approved scope in [#1140](https://github.com/nota-daw/nota/issues/1140)

## Nota context

The managed app and Settings UI own this feature. Follow the [architecture](../../ARCHITECTURE.md),
[contribution rules](../../CONTRIBUTING.md), and [design guide](../../DESIGN.md).

## User scenarios and testing

### P1 · Choose available plug-ins

A user can open Settings → Plug-ins, identify each scanned variant by name, vendor,
format and instrument/effect type, then toggle its Enabled checkbox. Disabled entries
remain editable in the table and disappear from choices for adding a new plug-in.
Re-enabling restores those choices. Rescanning and restarting preserve the choice.

### P2 · Review and deactivate duplicate formats

A user ranks available formats. Given the same instrument by the same vendor in VST2
and VST3, placing VST3 first previews VST2 for deactivation. Cancelling the review
leaves every checkbox as it was. Confirming makes the proposed changes together.
The action respects already disabled entries and leaves ambiguous matches for
individual review.

### P3 · Keep projects playable

A project saved using a VST2 variant opens with that same VST2 variant and its state
after the variant has been disabled. Instruments and effects already in a project
continue to work. Undo, project recovery, clipboard reconstruction and loading
saved device state retain access to the original format and ID.

### Edge cases

- A new or previously unseen entry starts enabled. An entry absent after a scan keeps
  its saved choice if it later returns with the same identity.
- A group with missing vendor or name, or multiple entries in the same format, is
  skipped. Case and outer whitespace do not distinguish names and vendors.
- If only one enabled entry remains in a group, the review proposes no deactivation.
  If the catalogue or selection changes while reviewing, review the new result
  before applying a different set of changes.

## Requirements

- **FR-001** Display all scanned external plug-ins in a scrollable table with a checkbox
  and name, vendor, format and kind columns. Scrolling over the catalogue or duplicate
  preview stops at that table's edges. Scrolling over the surrounding Settings page
  moves the page.
- **FR-002** Persist per-entry availability and format order across app restarts and scans.
- **FR-003** Use the saved availability in the places that offer new plug-ins to add.
- **FR-004** Order formats through Settings and show a preview before changing any
  availability through duplicate removal.
- **FR-005** On confirmation, disable the lower-ranked enabled variants in each
  unambiguous group. Keep the highest-ranked enabled variant.
- **FR-006** Preserve original plug-in lookup and state restoration for existing work.

## Success criteria

- Unchecking and rechecking one entry changes its availability in new-device pickers
  without restarting the app. Restarting and rescanning preserve the resulting state.
- In a catalogue with an enabled VST2/VST3 pair and an ambiguous group, confirmation
  disables exactly one entry. Cancelling disables zero entries.
- A project using the disabled variant reloads with the original ID and state.

## Assumptions

- VST3 precedes VST2 by default. The user can reorder any currently supported format.
- Matching requires a nonempty vendor and matching name, vendor and kind, with at most
  one entry per format. Format order is applied only through explicit confirmation.
- Settings are local to the app installation. Plug-in binaries and projects are unaffected
  by settings edits.

## Nota compliance checklist

- [x] AGPL-3.0-only headers for new source files.
- [x] Existing dependencies, no audio-thread work or device graph changes.
- [x] Preserve the existing native catalog and C ABI boundaries.
- [x] Verify selection, duplicate matching and saved project compatibility in smoke tests.
- [x] Update the changelog, feature inventory and EN/RU user docs.
- [x] Reuse Nota's themed controls and localized interface text.
