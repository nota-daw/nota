<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Feature Specification: Interface font

**Feature Branch**: `feat/ui-font-choice`

**Created**: 2026-12-25

**Status**: Implemented

**Mockup**: [`mockup.html`](mockup.html) — the Settings → Appearance row, its open dropdown and the worn-live state; both themes.

**Issue**: none — a user request during the 0.64.x cycle; the picker follows the shape of the pane's other rows.

## User Scenarios & Testing

### User Story 1 - The interface's words in any installed family (Priority: P1)

A musician finds the interface hard to read in Geist and picks another family installed on this
computer. The whole app's words wear it at once; the choice is saved and survives a restart.

**Independent Test**: Settings → Appearance → Interface font; pick a family, watch the pane's own
text change; reopen Settings and restart the app — the family stays.

**Acceptance Scenarios**:

1. **Given** the app default, **When** the picker offers the families, **Then** "App default (Geist)"
   is the first entry and the rest are the system's families, sorted.
2. **Given** a picked family, **When** the pick is made, **Then** the setting is written once and the
   coercion wears it over the app's Geist faces for every skin; the Scripts editor keeps its
   monospace, exactly like a skin's own `font.family`.
3. **Given** a picked family, **When** the picker goes back to the first entry, **Then** the setting
   clears and the app's faces return.
4. **Given** a saved family this computer no longer has, **When** the pane opens, **Then** the picker
   reads the default and the saved choice is not erased.

### User Story 2 - The wheel scrolls the open list (Priority: P2)

The list of families is long. Scrolling the wheel over the open dropdown scrolls it (Avalonia sends
the wheel of an open list to the light-dismiss overlay, so the window catches it).

## Notes

- The setting is `UiFont` (Settings.cs); the coercion is `NotaSkin.MapFamily` / `UserFamily`.
- Tests: `tests/Nota.ModularUiTest/AppearanceChecks.cs` (A3–A6).