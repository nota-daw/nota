# Feature Specification: CLAP, LV2 and VST2 plug-ins in Downloads

**Feature Branch**: `feat/161-store-plugin-formats`

**Created**: 2026-12-30

**Status**: Draft

**Issue**: [nota-daw/nota#1588](https://github.com/nota-daw/nota/issues/1588)

**Mockup**: [`mockup.html`](mockup.html) — Settings → Downloads → Plug-ins with the format filter and
the format in each row; agreed 2026-12-30

**Input**: User description: "Downloads: install CLAP, LV2 and VST2 plug-ins from the registry.
List all four formats, show each plug-in's format and let me filter by it. Install, update and
remove each one in its own format folder. Existing VST3 installs keep working. When a project
misses a CLAP, LV2 or VST2 plug-in that the registry has, offer to install it."

## Nota Context

**Feature area**:

- [ ] Engine (C++, `src/native/nota.engine`)
- [x] Managed app (C#, `src/managed/*`) — application, infrastructure, assistant tools
- [x] UI (Avalonia, `src/managed/Nota.App`) — follow `DESIGN.md`
- [ ] Plugin hosting (`pluginhost/`)
- [ ] Build / packaging / CI
- [ ] Docs only

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Install a plug-in of any format (Priority: P1)

A musician opens Settings → Downloads, finds a synth that exists only as CLAP, LV2 or VST2,
installs it and plays it, without leaving Nota or knowing where each format is kept.

**Why this priority**: It is the request. Without it the other formats stay a manual download.

**Independent Test**: From a test registry with one plug-in per format, install each one, find it
in the browser, then remove it.

**Acceptance Scenarios**:

1. **Given** a CLAP, LV2 or VST2 plug-in with a build for this computer, **When** it is installed,
   **Then** it lands in Nota's folder for that format and is in the browser with no restart or
   manual rescan.
2. **Given** an installed plug-in of any format, **When** the registry has a newer version, **Then**
   Update replaces it in the same folder and leaves nothing of the old version.
3. **Given** an installed plug-in of any format, **When** it is removed, **Then** its files are gone,
   it leaves the browser, and other plug-ins stay.
4. **Given** a download that is damaged, cancelled, or lacks the promised plug-in, **When** the
   install stops, **Then** a readable message says so and any earlier version still works.

---

### User Story 2 - Keep the VST3 plug-ins already installed (Priority: P1)

Someone who installed VST3 plug-ins with an earlier Nota updates the app. Everything is still
installed, still loads in projects, and can be updated or removed.

**Why this priority**: Losing installed plug-ins would break existing projects.

**Independent Test**: Start with a plug-in folder and install record written by 0.64.

**Acceptance Scenarios**:

1. **Given** VST3 plug-ins installed by an earlier version, **When** the new version starts,
   **Then** they show as installed and their files have not moved.
2. **Given** such a plug-in, **When** it is updated or removed, **Then** it works as before.

---

### User Story 3 - See and filter by format (Priority: P2)

A musician who prefers one format narrows the list to it and sees every plug-in's format in its row.

**Why this priority**: The list grows and mixes formats; installing works without the filter.

**Independent Test**: Compare the pane with the mockup, in a dark and a light theme.

**Acceptance Scenarios**:

1. **Given** the list, **When** it is shown, **Then** each row names its format beside its kind.
2. **Given** a picked format, **When** a kind or a search is added, **Then** only plug-ins that
   match all of them are listed.
3. **Given** a picked format or kind, **When** the filters are drawn, **Then** the counts of each
   row of filters respect the choice made in the other.
4. **Given** nothing matches, **When** the list is drawn, **Then** it says so in one line.

---

### User Story 4 - Get a project's missing plug-ins (Priority: P2)

A project from another computer uses a CLAP, LV2 or VST2 plug-in that isn't installed. Nota offers
the registry's copy, installs it and brings the device back with its saved sound.

**Why this priority**: VST3 already has it; the other formats would be silently worse.

**Independent Test**: Open a project that names one missing plug-in of each format.

**Acceptance Scenarios**:

1. **Given** a missing CLAP or LV2 plug-in, **When** the registry lists its identifier, **Then**
   that plug-in is offered even if its display name differs.
2. **Given** a missing VST2 or VST3 plug-in, **When** the registry lists its name in the same
   format, **Then** that plug-in is offered.
3. **Given** a missing plug-in that the registry has only in another format, **When** the project
   opens, **Then** it is not offered: the other format can't restore the saved sound.
4. **Given** several missing plug-ins of different formats, **When** the offer is accepted, **Then**
   all are installed and found before the project reopens.

---

### User Story 5 - Ask the assistant for them (Priority: P3)

An assistant lists, installs and removes store plug-ins of every format, and can tell formats apart.

**Why this priority**: The assistant uses the same store; leaving it at VST3 would mislead it.

**Independent Test**: List and install one plug-in of each format through the assistant's tools.

**Acceptance Scenarios**:

1. **Given** the plug-in list, **When** the assistant reads it, **Then** each entry has its format.
2. **Given** an install of any format, **When** it finishes, **Then** the answer names the
   catalog ids that can be added to a track.

### Edge Cases

- The new list can't be reached: the last saved copy of it is used, else the pane shows the error.
- An entry names a format this version doesn't know: that entry is skipped, the rest are listed.
- An entry has a plug-in file of another format than it declares: the install fails, nothing stays.
- The same name exists in two formats: both are listed and can be installed side by side.
- An installed plug-in's folder was deleted by hand: it shows as not installed.
- An installed plug-in later changes format in the registry: installing the update removes the
  copy in the old format's folder. If that can't finish (a project has the old copy loaded), the
  old copy stays installed and no second one is left.
- A format's store folder was taken out of the scan paths by the user: an install still finds the
  plug-in, as it does for VST3 today.
- A plug-in needs system libraries that are missing (some LV2 on Linux): the registry's note is
  shown in the row.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Downloads MUST list the registry's VST3, CLAP, LV2 and VST2 plug-ins.
- **FR-002**: Each plug-in row MUST show its format beside its kind.
- **FR-003**: Users MUST be able to filter by all formats or one format, together with the kind
  filter and search; counts MUST follow the agreed mockup.
- **FR-004**: Installing MUST put a plug-in in Nota's folder for its format, in a folder of its own.
- **FR-005**: Updating and removing MUST act on the folder of the installed copy's format.
- **FR-006**: The size and checksum check MUST apply to every format, and no installer or
  plug-in code may run during an install.
- **FR-007**: A failed or cancelled install MUST leave the earlier version as it was.
- **FR-008**: An install MUST be refused when a file it would place is not of the declared format.
- **FR-009**: Install records without a format MUST be read as VST3, and their files MUST NOT move.
- **FR-010**: After an install or removal only the affected formats' store folders are rescanned.
- **FR-011**: The missing plug-in offer MUST match CLAP and LV2 by identifier, VST2 and VST3 by
  name ignoring case, and always within the same format.
- **FR-012**: The assistant's plug-in list MUST give the format, and installs MUST return the
  catalog ids for every format.
- **FR-013**: The pane's introduction MUST name all four formats, and "Installed to" MUST name the
  common plug-in folder, or the format's folder when one format is picked.
- **FR-014**: Versions of Nota that install only VST3 MUST keep getting a VST3-only list.
- **FR-015**: The macOS, Windows and Linux marks in a row MUST have the same visual size and centre.

### Key Entities

- **Store plug-in**: a registry entry in exactly one format, with its kind, versions, builds, and
  the names (and, for CLAP and LV2, identifiers) it provides.
- **Installed plug-in**: what was installed, its version, its format and when.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: One plug-in of each of the four formats can be installed, updated and removed in
  tests on all three systems, with no files left behind.
- **SC-002**: Every VST3 plug-in installed by 0.64 is still listed as installed after the update.
- **SC-003**: Every listed plug-in with a build for the computer installs in at most one click
  from its row.
- **SC-004**: For a project missing one plug-in of each format, all four are offered.
- **SC-005**: No entry of a wrong format is ever offered for a missing plug-in.

## Assumptions

- **Dependency**: the all-format list must be published in `nota-daw/nota-plugins-registry` before
  this ships. It is prepared in a local branch there and not yet merged.
- One registry entry is one format. The same product in two formats is two entries.
- Audio Units are out of scope: the registry has none.
- Sorting, tag chips and a second source (#657), categories (#62) and installing from the browser
  (#1491) are out of scope.
- The picked format is not remembered after Settings closes, like the kind filter.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file carries the AGPL-3.0-only SPDX header
- [ ] No new dependency
- [ ] No audio-thread impact: store and settings code only
- [ ] No new managed/native crossing planned
- [ ] `tests/Nota.SmokeTest` extended for every format
- [ ] `CHANGELOG.md`, `FEATURES.md` and user docs (EN + RU) updated
- [ ] UI follows `DESIGN.md` and the agreed mockup
