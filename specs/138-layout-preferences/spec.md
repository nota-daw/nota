# Feature Specification: Layout page in Preferences

**Feature Branch**: `feat/1308-layout-preferences`

**Created**: 2026-12-17

**Status**: Draft (clarified 2026-12-17)

**Issue**: [nota-daw/nota#1308](https://github.com/nota-daw/nota/issues/1308) (milestone 0.63.2)

**Input**: User description: "Add a new Layout tab to Preferences. It gathers workspace-arrangement settings with a live preview of the main window layout on top (schematic of browser, arrangement, track headers and Detail panel, drawn from current choices; the block being configured is highlighted; updates as options change). Sections: (1) Detail panel placement — where the Detail panel docks, as option cards with title + one-line description (e.g. Bottom = full width along the bottom; Center = under the arrangement only, browser stays full height; Right = its own column on the right); (2) Track headers side — move the existing Left/Right track-header side setting (#72) out of Preferences → Appearance into Layout, presented as option cards in the same style; the saved value carries over unchanged. Appearance keeps its other options. Visual reference: another app's Layout settings page with a live preview at the top and sections made of a title, caption and selectable cards."

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Today's window, for reference**: the work area is the body (browser on the left, the
Arrangement or Session view beside it, then the docked Mixer and the Detail panel stacked
underneath across the body's full width) next to the side area (Scripts / Assistant), which
always takes the full height on the right. The Detail panel can also be popped out into its own
window and maximised to fill the body. The track-header side (Left / Right, #72) is a
two-button choice in Preferences → General → Appearance.

## Clarifications

### Session 2026-12-17

- Q: Which Detail panel placements? → A: Bottom and Center only; Right is out of scope.
- Q: In Center, where does the docked Mixer go? → A: it moves with the Detail panel, under the
  main view only; the browser runs full height.
- Q: Should the clip editor panel side (Editing, specs/125) move to Layout? → A: yes, as its own
  section; it is not drawn in the preview.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Choose where the Detail panel docks (Priority: P1)

A producer on a wide monitor wants the browser to run the full height of the window so the
sample list never gets cut short when the Detail panel is open. They open Preferences → Layout,
see a small diagram of the window, pick the placement card that keeps the browser full height,
watch the diagram change, and the main window rearranges at once.

**Why this priority**: it is the new capability of the issue; today the Detail panel position
cannot be changed at all.

**Independent Test**: open Layout, pick each placement in turn and check that the main window
rearranges immediately and that the choice is still there after restarting Nota.

**Acceptance Scenarios**:

1. **Given** the Detail panel is open in the default placement, **When** the user picks another
   placement card, **Then** the main window moves the Detail panel there immediately, without a
   restart, and the selected card is marked.
2. **Given** a placement other than the default was chosen, **When** Nota is restarted, **Then**
   the Detail panel opens in that placement and Layout shows that card selected.
3. **Given** the Detail panel is popped out into its own window or maximised, **When** the user
   changes the placement, **Then** the pop-out window or maximised state is kept, and the new
   placement applies when the panel is docked or restored again.
4. **Given** the Detail panel is hidden, **When** the user changes the placement, **Then**
   nothing appears; the next time the panel is shown it uses the new placement.

---

### User Story 2 - Track-header side lives in Layout (Priority: P1)

A user who previously switched the track headers to the right opens Preferences after updating
and finds the setting under Layout, still set to Right, shown as two cards like the Detail
panel placement.

**Why this priority**: it is the other half of the issue and moves an existing, saved setting;
breaking the saved value would be a regression.

**Independent Test**: with track headers saved as Right, open Layout and check that Right is
selected; switch to Left and check the Arrangement updates at once; check Appearance no longer
offers the choice.

**Acceptance Scenarios**:

1. **Given** the track headers were saved on the right before this change, **When** the user
   opens Layout, **Then** the Right card is selected and the Arrangement still shows the headers
   on the right.
2. **Given** Layout is open, **When** the user picks Left or Right, **Then** the Arrangement and
   Session headers move immediately and the choice is saved.
3. **Given** the user opens Appearance, **Then** the track-header choice is no longer there, and
   the other Appearance options (theme, accent, Detail tab labels, menu row on Windows / Linux)
   are unchanged.
4. **Given** the track-header side is changed elsewhere (the View menu), **When** Layout is on
   screen, **Then** Layout and its preview follow the new value.

---

### User Story 3 - Live preview of the window (Priority: P2)

Before committing to a choice, the user wants to see what it does. The top of the Layout page
shows a schematic of the main window — browser, main view with its track-header strip, Detail
panel and the side area — drawn from the current choices. Hovering or focusing a section
highlights the block it controls, and the drawing updates the moment a card is picked.

**Why this priority**: it makes the choices self-explanatory, as in the reference, but the
settings are usable without it.

**Independent Test**: open Layout, change each choice and check that the schematic redraws to
match the main window; hover each section and check that the right block is highlighted.

**Acceptance Scenarios**:

1. **Given** Layout is open, **Then** the preview shows the browser, the main view with the
   track-header strip on the chosen side, and the Detail panel in the chosen placement.
2. **Given** Layout is open, **When** the user picks a different card, **Then** the preview
   redraws in the same moment, matching the main window.
3. **Given** the pointer or keyboard focus is on the Detail panel section, **Then** the Detail
   panel block is highlighted in the preview; on the track-header section, the track-header strip
   is highlighted. With neither, the Detail panel block is highlighted, as in the reference.
4. **Given** any of the four colour themes, **Then** the preview reads clearly (blocks, seams and
   highlight distinguishable) in each.

---

### User Story 4 - Clip editor panel side lives in Layout (Priority: P3)

The user looks for every "where does it sit" choice in one place and finds the clip editor's
side panel choice (Left / Right) on the Layout page, with the value they saved before.

**Why this priority**: it gathers an existing layout choice on the new page; it adds no new
capability.

**Independent Test**: with the clip editor panel saved as Right, open Layout and check Right is
selected; switch it and check an open clip editor follows; check Editing no longer offers it.

**Acceptance Scenarios**:

1. **Given** the clip editor panel was saved on the right, **When** the user opens Layout,
   **Then** the Right card is selected.
2. **Given** a clip editor is open, **When** the user picks the other card, **Then** the panel
   moves immediately, as it does from Editing today.
3. **Given** the user opens Editing, **Then** the clip editor panel choice is gone and the other
   Editing options are unchanged.

---

### Edge Cases

- A window too small for the chosen placement: the panels keep their existing minimum sizes and
  the existing fit-to-window rules; the main view never collapses below its current minimum.
- The docked Mixer is open together with the Detail panel: the two keep their order (Mixer
  above Detail) and move together: in Center both sit under the main view only and the browser
  runs full height beside them; in Bottom both span the body's full width.
- The browser is hidden: the "full width" and "under the main view only" placements look the
  same; the preview still shows the browser block, dimmed or not, as the plan decides.
- The side area (Scripts / Assistant) is open: it keeps its full height on the right in every
  placement; the Detail panel never goes under it.
- The Detail panel's saved height (#305, specs/134) keeps working in every bottom placement;
  double-click on its edge still resets it.
- Settings saved by an older Nota (no placement stored) open in the default placement.
- A settings file with an unknown placement value (a later version) falls back to the default.
- Keyboard: the cards are reachable with Tab and selectable with arrow keys / Space, with
  accessible names that read the title.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Preferences MUST have a new page, **Layout**, in the General group next to
  Appearance, with a title, a one-line subtitle and its own icon, localised in every interface
  language Nota ships.
- **FR-002**: The Layout page MUST open with a live preview: a schematic of the main window
  showing the browser, the main view with its track-header strip, the Detail panel and the side
  area, drawn from the current Layout choices.
- **FR-003**: The preview MUST redraw immediately when a Layout choice changes, from this page
  or from anywhere else in the app, and MUST highlight the block of the section the user is
  pointing at or focused on (Detail panel by default).
- **FR-004**: The Layout page MUST have a **Detail panel** section with a heading, a one-line
  caption and one selectable card per placement; each card has a title and a one-line
  description, and exactly one card is selected.
- **FR-005**: The placements offered MUST be exactly two: **Bottom** — full width along the
  bottom of the body, under the browser and the main view (today's behaviour, the default); and
  **Center** — under the main view only, the browser stays full height. A right-hand column is
  out of scope (see Assumptions).
- **FR-005a**: The docked Mixer MUST follow the Detail panel's placement: in Center the Mixer and
  the Detail panel stack under the main view only, with the browser full height beside them.
- **FR-006**: Picking a placement MUST rearrange the main window immediately, keep the Detail
  panel's content, open tab, selection and saved height, and be saved so it survives a restart.
- **FR-007**: The pop-out Detail window and the maximised Detail panel MUST keep working in every
  placement; the placement applies whenever the panel is docked and not maximised.
- **FR-008**: The Layout page MUST have a **Track headers** section with a heading, a caption and
  two cards, **Left** and **Right**, in the same card style as the Detail panel section.
- **FR-009**: The track-header choice MUST use the existing saved setting, so a value saved before
  this change shows up unchanged; picking a card moves the headers at once, as the Appearance
  choice does today.
- **FR-010**: The track-header choice MUST be removed from the Appearance page; every other
  Appearance option stays where it is and works as before.
- **FR-011**: Links or menu items that today open the track-header setting in Appearance (if any)
  MUST open the Layout page instead.
- **FR-012**: The cards MUST be operable by keyboard and expose their title and state to
  assistive technology; the selected card is marked visually and by state, not by colour alone.
- **FR-013**: The page MUST follow the Nota design language in all four colour themes (flat grey
  shell, the picked state in the soft accent tint, sentence-case labels).
- **FR-014**: The Layout page MUST also have a **Clip editor panel** section — the existing Left /
  Right choice for the clip editor's side panel (specs/125) — moved from the Editing page, shown
  as two cards in the same style. It uses the existing saved setting (values saved before carry
  over), applies immediately as today, and is removed from Editing; the other Editing options stay.
- **FR-015**: While the Clip editor panel section is pointed at or focused, the preview MUST
  highlight the Detail panel block (where the clip editor lives); the preview does not draw the
  clip editor's inner panel.

### Key Entities

- **Detail panel placement**: a saved, app-wide choice among the placements in FR-005; default
  Bottom; unknown values read as the default.
- **Track-header side**: the existing saved Left / Right choice (#72); unchanged in meaning and
  storage, only shown on a different page.
- **Clip editor panel side**: the existing saved Left / Right choice (specs/125); unchanged in
  meaning and storage, only shown on a different page.
- **Layout preview**: a drawing derived from the two choices above and from which section is
  highlighted; it stores nothing.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user can change the Detail panel placement in at most two clicks after opening
  Preferences → Layout, and the main window shows the new placement within the same frame as
  the click (no restart, no visible flicker of the panel's content).
- **SC-002**: 100% of users who had the track headers on the right before updating still have
  them on the right after updating, and find the choice selected on the Layout page.
- **SC-003**: For every combination of placement and track-header side, the preview matches the
  main window's arrangement (checked against a screenshot of each combination).
- **SC-004**: Every placement keeps the Detail panel's content, tab, selection and height when
  switched while the panel is open — zero lost edits or reset scroll positions in manual tests.
- **SC-005**: The Layout page passes a keyboard-only walk-through (reach and change every choice
  without the mouse) in all four colour themes.

## Assumptions

- The setting is app-wide (stored with the other preferences), not per project.
- Bottom (today's arrangement) stays the default, so nothing changes for anyone who never opens
  Layout.
- The side area (Scripts / Assistant) keeps its full-height column on the right in every
  placement and is drawn in the preview as a fixed block.
- A **Right** placement (the Detail panel as its own column) is out of scope for this issue: the
  device chain and the clip editors are laid out horizontally and would need a vertical layout
  first. It can be a later issue.
- The Detail tab label style (icons / text) stays in Appearance: it is about how the tabs look,
  not where panels go.
- The menu row choice on Windows / Linux stays in Appearance, as the issue asks.
- No engine, project format or MCP change: this is desktop UI and preferences only.
- The user docs (nota-docs, EN + RU) and FEATURES.md are updated through their skills, and the
  Preferences screenshots re-shot.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency
- [x] Audio-thread impact considered: none — UI and preferences only
- [x] Managed/native crossings: none added
- [x] Engine readability & architecture gates: no native code touched
- [x] Smoke-test impact assessed: no engine behaviour change
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned, plus FEATURES.md and user docs via the nota-features / nota-docs skills
- [x] UI change → follows `DESIGN.md` (Studio design language)
