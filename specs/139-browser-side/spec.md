# Feature Specification: Browser panel side

**Feature Branch**: `feat/139-browser-side`

**Created**: 2026-12-18

**Status**: Draft

**Issue**: [nota-daw/nota#624](https://github.com/nota-daw/nota/issues/624) (milestone 0.63.2)

**Input**: User description: "Issue #624 asks for two things, both modelled on Studio One:
(1) the browser panel should be placeable on the right side of the main window, and
(2) the piano roll should show note names on its note rows. Product direction on top of the
issue: everything introduced here must be an option in Preferences, and the default must keep
today's behaviour ('по-старинке' — the old way). Note that outcome (2) already ships as the
existing 'Label every note in the piano roll' option (Settings → General → Editing, added by
#407, default off = only C rows labelled), so this spec covers outcome (1) as new work and
records outcome (2) as already satisfied — verified, not rebuilt."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Browser on the right (Priority: P1)

A producer who keeps the Assistant/Scripts side area open on the right wants the browser next
to it, or simply prefers the browser on the right like Studio One. They open
Preferences → Layout, pick "Right" in the new Browser section, and the main window moves the
browser to the right side at once — the arrangement keeps its width behaviour, the browser
keeps the width it was dragged to, and its tabs, fold state and last tab are untouched.

**Why this priority**: it is the whole new capability of the issue; today the browser can
only sit on the left.

**Independent Test**: open Preferences → Layout, pick each side in turn and check that the
main window rearranges immediately, that the choice survives a restart, and that folding,
resizing and tab switching all still work on the new side.

**Acceptance Scenarios**:

1. **Given** the browser is on its default side, **When** the user picks the other side in
   Preferences → Layout, **Then** the main window moves the browser there immediately, without
   a restart, and the picked card is marked.
2. **Given** a side other than the default was chosen, **When** Nota is restarted, **Then** the
   browser opens on that side and Layout shows that card selected.
3. **Given** the browser is on the right, **When** the user drags the splitter, folds the
   browser to its rail, or switches tabs, **Then** everything behaves as it does on the left
   (the icon rail hugs the window's right edge, the width drag keeps its limits, the fold
   hugs the rail).
4. **Given** the Detail panel placement is "Center" (browser full height) and the browser is
   on the right, **When** the user opens the Detail panel, **Then** the browser still runs
   full height on the right and the Detail panel sits under the main view only.
5. **Given** a fresh install (no saved choice), **When** the user opens the window, **Then**
   the browser is on the left, exactly as today.

---

### User Story 2 - Note names stay available, unchanged by default (Priority: P2)

A beginner who wants every piano-roll row labelled turns on "Label every note in the piano
roll" in Settings → General → Editing; everyone else keeps seeing today's labels (C rows in
chromatic mode, scale notes with the scale on). This story verifies the existing option
already covers the issue's note-names request — no new behaviour is introduced.

**Why this priority**: the issue asks for it, but it already ships (#407) as an option whose
default is the old behaviour, which is exactly the product direction; this story is
verification, not new code.

**Independent Test**: with the option off, only C rows are labelled in a chromatic piano roll;
with it on, every row is labelled when rows have room; the setting round-trips through a
restart.

**Acceptance Scenarios**:

1. **Given** the option is off (the default), **When** the user opens a chromatic piano roll,
   **Then** only C rows carry a note name, as before.
2. **Given** the option is on, **When** rows are tall enough, **Then** every row in the keys
   column carries its note name.

---

### Edge Cases

- **Detail placement "Center" with the browser on the right**: the bottom panels (Mixer,
  Detail) must sit under the main view's column — i.e. the column that is *not* the browser's
  — while the browser spans every row on the right. The span logic must key off the browser's
  current column, not a hard-coded one.
- **Detail panel maximised / browser hidden**: the browser column collapses to zero on either
  side; nothing about the side choice changes that.
- **Browser folded to its rail on the right**: the rail hugs the window's right edge; the
  splitter is hidden; unfolding restores the remembered width on the right.
- **Splitter double-click (reset width)**: still resets the browser column to its default
  width on either side.
- **Anything that measures "the browser's width" from the first grid column** (e.g. the
  Assistant's pop-out geometry) must measure the browser's actual column, whatever side it is
  on.
- **Settings written by older versions** (no browser-side value): read as Left — the default,
  today's behaviour.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The app MUST offer a user preference for which side of the main window the
  browser panel sits on, with exactly two values: left and right.
- **FR-002**: The preference MUST default to left, so existing installs and fresh installs
  keep today's layout with no action from the user.
- **FR-003**: The preference MUST be reachable in Preferences → Layout (the page that already
  gathers window-layout choices), presented in the same card style as the existing sections,
  with the current choice marked.
- **FR-004**: Changing the preference MUST move the browser panel to the chosen side
  immediately, without a restart, and MUST NOT reset the browser's fold state, current tab,
  last-tab memory or dragged width.
- **FR-005**: The choice MUST persist across restarts (it is an app setting on this computer,
  like the track-header side and the Detail placement).
- **FR-006**: On the right side, the browser MUST keep working as it does on the left: the
  splitter resizes it within the same width limits, double-click reset works, folding to the
  rail works, and the panel MUST mirror inside — the icon rail hugs the window's edge, the
  divider faces the body, and the active tab's tick follows.
- **FR-007**: The Layout page's preview diagram MUST reflect the chosen side (the browser
  block drawn on the right when Right is chosen), including together with the Detail placement
  and the track-header side.
- **FR-008**: With the Detail placement "Center", the bottom panels MUST stay under the main
  view regardless of which side the browser is on.
- **FR-009**: The note-names outcome of #624 MUST remain covered by the existing
  "Label every note in the piano roll" option, default off (old behaviour); this feature adds
  no new piano-roll labelling behaviour.

### Key Entities

- **Browser side preference**: the stored choice (left / right) plus its resolution rule
  (anything unrecognised or missing reads as left).
- **Browser column position**: which grid column of the main window's body hosts the browser,
  the splitter and the width limits; derived from the preference, consumed by the layout code
  that positions panels and measures widths.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user can move the browser from the left to the right side in at most two
  interactions (open Preferences → Layout, pick the card) and see the result immediately.
- **SC-002**: 100% of existing installs (settings file without the new value) open with the
  browser on the left — the layout they had.
- **SC-003**: After choosing a side, the choice is still in effect after an app restart in
  100% of tests.
- **SC-004**: With the browser on the right, fold / unfold / resize / tab-switch all behave
  identically to the left side (verified by the same checks run on both sides).
- **SC-005**: The piano-roll labelling behaviour is unchanged for users who never touched the
  existing option (verified by the existing tests staying green).

## Assumptions

- The option belongs on the Settings → Layout page (specs/138 already gathered the window
  layout choices there: Detail placement, track headers, clip editor panel side). Adding the
  browser side there keeps one home for layout choices; no View-menu toggle is added (out of
  issue scope).
- "Browser tab on the right side" in the issue means the whole browser panel docked on the
  window's right, as in Studio One — not moving individual tabs. The panel mirrors inside
  with the side (the icon rail hugs the window's edge, the divider faces the body); the body's
  contents (search, lists, text) are not mirrored — reading direction is unchanged.
- The side is a per-user app setting (like track headers and Detail placement), never a
  per-project setting; Nota Remote / Nota NX are not involved.
- The note-names half of #624 is considered delivered by #407's existing option (default off =
  old behaviour), which matches the product direction "option in settings, default as before";
  this spec verifies it instead of rebuilding it.
- The engine (C++) is untouched: this is purely a managed-app / presentation change.