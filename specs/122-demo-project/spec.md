# Feature Specification: Demo project

**Feature Branch**: `feat/demo-project`

**Created**: 2026-12-05

**Status**: Implemented

**Input**: User description: "Issue nota-daw/nota#124 — Demo project after first DAW open. Offer a demo project when Nota is opened for the first time." Maintainer note on the issue: "the project must use built-in tools and CC-0 materials."

**Issue**: [nota-daw/nota#124](https://github.com/nota-daw/nota/issues/124) (`good first issue`, `help wanted`).
Builds on [specs/004](../004-default-project-template/) (the new-project returns and the undo
baseline) and [specs/048](../048-preset-state/) (factory preset tags).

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

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A first launch offers a song to play (Priority: P1)

Someone opens Nota for the first time. The start window has nothing in its recent list yet;
next to **New project** and **Open project…** it offers **Open demo project**. One click opens
a finished short song; pressing play plays it.

**Why this priority**: This is the issue's request. A new user sees what Nota sounds like and how a
song is put together in it before building one of their own.

**Independent Test**: Start Nota with an empty recent-projects list → the start window shows
**Open demo project**. Click it → the start window closes and the song is open; Space plays it.

**Acceptance Scenarios**:

1. **Given** no recent projects, **When** the start window opens, **Then** it shows **Open demo project** after **Open project…**, with a tooltip saying what it is.
2. **Given** at least one recent project, **When** the start window opens, **Then** it looks as it does today (no demo button).
3. **Given** the start window offers the demo, **When** the user clicks it, **Then** the start window closes and the demo song is the open project.

---

### User Story 2 - Open the demo any time (Priority: P1)

A user who skipped it, or has since made projects, opens the demo from **Help → Open demo
project** or from the command palette (it is found by "demo", "example", "tutorial").

**Why this priority**: The start window only offers it once there is nothing else to show; the
demo has to stay reachable afterwards.

**Independent Test**: With any project open, choose **Help → Open demo project** → the demo opens
(after the usual save prompt if there were changes).

**Acceptance Scenarios**:

1. **Given** the current project has no unsaved changes, **When** the user chooses **Help → Open demo project**, **Then** the demo opens.
2. **Given** the current project has unsaved changes, **When** the user chooses it, **Then** Nota asks to save first, as opening another project does; **Cancel** keeps the current project.
3. **Given** the command palette is open, **When** the user types "demo", **Then** **Open demo project** is listed under Help.

---

### User Story 3 - A song to take apart (Priority: P2)

The demo shows the parts of Nota a song is made of: a Drum Rack with a factory kit, built-in
instruments playing factory presets, arrangement clips in named sections, Session scenes, a group,
sends to the Reverb and Delay returns, and an automation lane. The user can solo, mute, open clips
and change anything.

**Why this priority**: A demo that only plays is a recording; one that can be explored teaches the
app.

**Independent Test**: Open the demo; the Arrangement shows five named tracks in a Rhythm group and
alongside, four sections, the pad's Volume lane; the Session shows four named scenes; each
instrument's card names its factory preset.

**Acceptance Scenarios**:

1. **Given** the demo is open, **When** the user looks at the Arrangement, **Then** there are tracks **Drums**, **Bass** (both in the group **Rhythm**), **Keys**, **Pad**, **Lead** and the returns **Reverb** and **Delay**; sections **Intro**, **Verse**, **Drop**, **Outro**.
2. **Given** the demo is open, **When** the user plays it from the start, **Then** every section is heard and nothing clips.
3. **Given** the demo is open, **When** the user switches to the Session, **Then** scenes **Intro**, **Verse**, **Drop** and **Outro** hold loops of each section's parts.
4. **Given** the demo is open, **When** the user opens an instrument, **Then** its card shows the factory preset it plays, unmodified.

---

### User Story 4 - The demo stays the demo (Priority: P2)

The demo opens as a new, untitled project named after the song. Nothing in it can be undone (it
is the starting point), and the first save asks where to save it, so the demo can never be
overwritten.

**Why this priority**: Users will change the demo; they must not lose it, and Undo must not take
the song apart.

**Independent Test**: Open the demo; the window title shows "Night Drive", Undo is disabled; ⌘S
shows the save dialog with "Night Drive.nota" suggested.

**Acceptance Scenarios**:

1. **Given** the demo has just been opened, **When** the user looks at the window title and the Edit menu, **Then** the title shows the song's name and there is nothing to undo.
2. **Given** the demo is open, **When** the user saves, **Then** the save dialog opens with the song's name as the suggested file name.
3. **Given** the demo has been saved as "My song", **When** the user later chooses Save As, **Then** the project is "My song" and the demo is unchanged (it is built anew each time).

### Edge Cases

- The factory drum kits are still being rendered in the background on a first launch: the demo's kit is rendered on demand (rendering is serialized), so the song opens complete.
- A factory preset or the kit cannot be loaded: the rest of the song is still built, and the status line names the first thing that failed.
- The interface is in another language: menus, the button, its tooltip and the status line are translated; the song's own names (tracks, clips, sections, scenes) stay as written, like any project's content.
- **Show on startup** is off: there is no start window; **Help → Open demo project** still opens it.
- Nota crashes while an unsaved demo is open: crash recovery restores it as an untitled project (the song's name is not part of the snapshot).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The start window MUST offer **Open demo project** when the recent-projects list is empty, and MUST NOT show it otherwise.
- **FR-002**: **Help → Open demo project** and a command-palette command MUST open the demo at any time.
- **FR-003**: Opening the demo MUST go through the same unsaved-changes prompt as opening a project.
- **FR-004**: The demo MUST be built only from what ships with Nota — built-in instruments and effects, factory presets and a factory drum kit (synthesized by Nota from its recipe). It MUST NOT read audio files, third-party plug-ins or anything downloaded.
- **FR-005**: The demo MUST contain a Drum Rack, at least three built-in instruments with factory presets, arrangement clips in named sections, named Session scenes, a group, sends to the Reverb and Delay returns, and an automation lane; it MUST set its tempo, time signature and key.
- **FR-006**: The demo MUST open untitled and unmodified with nothing to undo; the window title MUST show the song's name, and the first save MUST ask where, suggesting the song's name.
- **FR-007**: Played from the start, the demo MUST be heard in every section, every part MUST be heard on its own, and the mix MUST NOT clip.
- **FR-008**: Saving the demo and opening it again MUST give the same song, without warnings.
- **FR-009**: All interface text MUST go through `Loc`; the song's own names MUST NOT be localized.
- **FR-010**: If part of the demo cannot be loaded, the rest MUST still be built and the status line MUST say what failed.

### Key Entities

- **Demo song**: built in code by the app (tracks, devices, presets, notes, sections, scenes, mix), not shipped as a project file. No project-format change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On a first launch, a user hears a complete song in two actions: **Open demo project**, then play.
- **SC-002**: Building the song takes under half a second, the first render of its kit included.
- **SC-003**: The smoke test (`--demo`) builds, plays, saves and reloads the demo and passes.
- **SC-004**: The feature adds no audio or other binary assets to the repository or the installers.

## Assumptions

- "Opened for the first time" is read as "nothing in the recent-projects list": Nota keeps no separate first-run flag, and a user who cleared the list loses nothing by seeing the offer again.
- The song is built in code rather than shipped as a `.nota` bundle: nothing to package per platform, it cannot fall behind the project format, and the factory kits are rendered on the user's machine anyway.
- The demo's notes and arrangement were written for this feature; the only material in it is that note data.
- A walkthrough of the demo in the user manual (nota-docs) is a follow-up.
