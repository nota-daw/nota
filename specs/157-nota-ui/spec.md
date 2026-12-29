# Feature Specification: Nota.UI library and Showcase

**Feature Branch**: `feat/157-nota-ui`

**Created**: 2026-12-29

**Status**: Draft

**Input**: Issue [nota-daw/nota#1557](https://github.com/nota-daw/nota/issues/1557): one shared library with Nota's reusable controls and styles, a Showcase app that presents them on desktop, web, Android and iOS, and a package other people can install.

**Mockup**: [`mockup.html`](mockup.html) — the Showcase with every page, the four themes, text size, search, and the desktop and phone layouts. Agreed on 2026-12-29. Its code samples are proposals, not a settled API.

## Nota Context

**Feature area**:

- [ ] Engine (C++, `src/native/nota.engine`)
- [ ] Managed app (C#, `src/managed/*`)
- [x] UI (Avalonia) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`)
- [x] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md), [`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

## Clarifications

### Session 2026-12-29

- Q: Under which licence is the Nota.UI package released? → A: The library is built under AGPL-3.0-only while its authors are asked to agree to MIT. The first public package waits for their answers.
- Q: When do the controls move, given the refactoring in #1247? → A: In parallel, in small pull requests, one group of controls at a time. Updating the #1247 plan is the first step.
- Q: What can another app do with themes in the first version? → A: Use the four built-in themes, set its own accent colour, and supply its own theme in Nota's theme file format. The classic look and the online theme catalogue stay in Nota.
- Q: Which .NET and Avalonia versions does the package support? → A: .NET 10 and Avalonia 12, the same as Nota.
- Q: How often does CI build the Showcase for every platform? → A: Together with each Nota release. The package has the same version as Nota.

## Terms

- **Library**: `Nota.UI`.
- **Shared control**: a control that at least two separate parts of Nota use, or that any audio app could use, and that knows nothing about the engine, a project or one particular device.
- **Device view**: a view that draws one device, such as Twin or Prism. It is never a shared control.
- **Showcase**: `Nota.UI.Showcase`, the gallery app.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Nota runs on the shared library (Priority: P1)

A Nota developer changes how a knob looks. They change it in one place, the library, and every screen in Nota follows. People who make music with Nota notice nothing: the app looks and behaves as it did.

**Why this priority**: Everything else is built on the library. If Nota did not use it, there would be two copies of each control and they would drift apart.

**Independent Test**: Build Nota on the library, run the existing test suites, and compare screenshots of the main screens with those taken before the move, in all four themes.

**Acceptance Scenarios**:

1. **Given** a project saved before the move, **When** it is opened after the move, **Then** every main screen looks the same in all four themes.
2. **Given** any shared control in Nota, **When** the user drags, resets, types a value, uses automation or MIDI Learn, **Then** it responds as before, with the same undo steps.
3. **Given** the app in a language other than English, **When** a shared control shows text, **Then** the text is translated as before.
4. **Given** a user theme or a changed text size, **When** the user switches to it while Nota runs, **Then** shared controls follow at once, as before.
5. **Given** a change that makes the library depend on another part of Nota, **When** the checks run, **Then** they fail and name the dependency.

---

### User Story 2 - See the whole design language in one app (Priority: P2)

A designer or developer opens the Showcase. They read the guideline pages, find a control by name, try it, look at each of its states and copy the code. They switch the theme and see the page change.

**Why this priority**: It makes the library reviewable, and it proves the controls work outside Nota.

**Independent Test**: Run the Showcase on a desktop without Nota installed, visit every page in every theme, and compare it with the mockup.

**Acceptance Scenarios**:

1. **Given** the Showcase is open, **When** the user looks at the page list, **Then** it has a Guideline group (Overview, Colours, Type, Text states, Shapes and depth, Icons) and a Controls group with a page for each control family.
2. **Given** a control page, **When** it opens, **Then** each control has a working example, its states side by side with their names, and code that can be shown and selected.
3. **Given** any page, **When** the user picks another theme or text size, **Then** the page changes at once and stays where it was.
4. **Given** the search field, **When** the user types part of a control's name, **Then** only matching pages are listed. With no match, one line says so.
5. **Given** the Colours or Icons page, **When** the user clicks an entry, **Then** its key is copied and a short message confirms it.
6. **Given** a new public control with no example in the Showcase, **When** the checks run, **Then** they fail and name the control.

---

### User Story 3 - Open the Showcase in a browser (Priority: P2)

Someone who has heard about Nota's controls opens a link and tries them, with nothing to install.

**Why this priority**: It is the easiest way to show the library to other people. It needs the Showcase first.

**Independent Test**: Serve the web build from a plain static host and go through every page in current versions of Chrome, Edge, Firefox and Safari.

**Acceptance Scenarios**:

1. **Given** a current desktop browser, **When** the page has loaded, **Then** the Showcase has the same pages, controls and themes as on the desktop.
2. **Given** the web build is loading, **When** the user waits, **Then** they see that it is loading. If it cannot start, they see a message, not an empty page.
3. **Given** a narrow browser window, **When** it is as narrow as a phone, **Then** the phone layout from the mockup is used.

---

### User Story 4 - Use the library in another app (Priority: P3)

A developer of another audio app installs the package, adds the theme and places a knob bound to their own data. They never need Nota's source.

**Why this priority**: It opens the library to others, but only makes sense once the controls have a settled public form.

**Independent Test**: In an empty app outside this repository, install the package from a local folder and follow its README.

**Acceptance Scenarios**:

1. **Given** an empty app, **When** the developer follows the README, **Then** the app shows a themed knob with the right font.
2. **Given** a value in the developer's data, **When** it is bound to a control, **Then** changes go both ways, and the app can tell when a drag begins and ends.
3. **Given** the package page, **When** the developer reads it, **Then** it states the licence, the supported versions, and links to the source and the Showcase.
4. **Given** an app with its own theme file and accent colour, **When** it applies them, **Then** every control from the library follows at once.
5. **Given** an app that sets no language or automation, **When** it uses any public control, **Then** the control works, with English text and no automation marks.

---

### User Story 5 - Open the Showcase on a phone or tablet (Priority: P3)

A developer who targets Android or iOS opens the Showcase on a device and checks how the controls look there.

**Why this priority**: It widens where the library is known to work. It needs extra tools and, for iOS, a Mac.

**Independent Test**: Install the build on an Android emulator and an iOS simulator and go through every page.

**Acceptance Scenarios**:

1. **Given** a phone, **When** the Showcase opens, **Then** there is one column, and a menu button opens the page list.
2. **Given** any page on a phone, **When** the user scrolls and turns the device, **Then** nothing is cut off at the sides and the page keeps its place.
3. **Given** a knob or slider in a scrolling page, **When** the user drags it with a finger, **Then** its value changes and the page does not scroll.

---

### Edge Cases

- A control uses something only the desktop has, such as holding the pointer in place during a drag: elsewhere it does without, and the drag still works.
- A control is shared, but one of its features needs the engine or a project: the feature stays in Nota and is attached from outside.
- A control's text has no translation: English is shown.
- An app uses the library without choosing a theme: Studio Dark applies.
- An app's own accent colour is hard to read on a theme: the library adjusts its lightness, or refuses it and says why, as Nota does today.
- An app already has its own accent colour or a control with the same name: the library does not change controls it does not own, beyond the standard ones its theme is documented to style.
- A user theme file is damaged: Nota handles it as it does today.
- The clipboard is not available, for instance when a browser refuses it: the Showcase says that nothing was copied.
- The window is too small for the desktop layout: the phone layout is used, not a cut-off page.

## Requirements *(mandatory)*

### Functional Requirements

**Library**

- **FR-001**: The library MUST contain the four built-in themes, the type scale, corners, sizes, spacing, depth, the Geist fonts and the icon set.
- **FR-002**: The library MUST contain the styles for standard buttons, fields, check boxes, dropdowns, menus, tabs, lists and tooltips.
- **FR-003**: The library MUST contain the shared controls shown in the mockup, the base for graphs, and any other control that meets the definition in Terms.
- **FR-004**: The library MUST NOT contain device views, the splash art, the classic look, the online theme catalogue or anything else that serves one Nota feature.
- **FR-027**: An app MUST be able to choose a built-in theme, set its own accent colour, and supply its own theme in Nota's theme file format, all while it runs. A theme file with a mistake MUST be refused with a message that names the mistake, and the current theme stays.
- **FR-005**: The library MUST NOT depend on the engine or on any other part of Nota. An automatic check MUST enforce this.
- **FR-006**: Nota MUST use the library for everything that moved. No second copy may remain.
- **FR-007**: The move MUST NOT change how Nota looks or behaves, its settings, its project files or its user themes. Nota's classic look MUST still apply to controls that moved.
- **FR-008**: Translation, automation marks, MIDI Learn and undo MUST keep working in Nota, and the library MUST work without them.
- **FR-009**: The move MUST run beside #1247 in small pull requests, each moving one group of related controls and reviewable on its own, with Nota working after every one. A move MUST NOT include a redesign or a behaviour fix.

**Public form**

- **FR-010**: Every public control MUST let an app set its value, range, default and label, bind them to data, and learn when a change begins and ends.
- **FR-011**: Every public control and theme key MUST have a short description for developers.
- **FR-012**: What is not meant for other apps MUST NOT be public.

**Showcase**

- **FR-013**: The Showcase MUST have the pages, layout and behaviour of the agreed mockup.
- **FR-014**: Every public control MUST appear in the Showcase with a working example, its states and code. An automatic check MUST fail when one is missing.
- **FR-015**: The Showcase MUST use only the library, never Nota itself.
- **FR-016**: Theme and text size MUST switch without a restart.
- **FR-017**: The Showcase MUST run on Windows, macOS, Linux and in current desktop browsers.
- **FR-018**: The Showcase MUST build for Android and iOS, and open and scroll every page there.
- **FR-019**: The Showcase MUST have its own solution. Building Nota MUST NOT need the web, Android or iOS tools.
- **FR-020**: The Showcase MUST be usable with a keyboard on the desktop: the page list, search, theme, and every control that Nota lets a keyboard reach.

**Package**

- **FR-021**: The library MUST be available as one package, `Nota.UI`, that includes its themes, fonts, developer descriptions, README and licence texts, including the font licence.
- **FR-028**: The package MUST support the same .NET and Avalonia major versions as Nota, today .NET 10 and Avalonia 12, and state them. Dropping a version counts as a breaking change in the package's list of changes.
- **FR-022**: Each Nota release MUST build the package and the Showcase for every platform, and try the package in an empty app. Pull requests MUST NOT wait for these builds; the checks in FR-005 and FR-014 still run on them.
- **FR-023**: Publishing a package version MUST need a maintainer's explicit approval.
- **FR-024**: The package MUST have the same version as the Nota release it is built with, and a list of changes to the library for each version, breaking changes first.
- **FR-025**: The first public package version MUST wait until everyone whose work remains in the library has agreed to MIT in writing, or a maintainer has decided otherwise. Until then the library carries AGPL-3.0-only.
- **FR-026**: The repository MUST record who agreed and where. Work by anyone who has not agreed MUST be replaced or left out before the library is offered under MIT.

### Key Entities

- **Theme**: a named set of colours, dark or light, that gives every colour key a value.
- **Shared control**: a control with a value or state, a set of visual states, and a public form.
- **Showcase page**: a guideline topic or a control family, with a name, search words and examples.
- **Example**: a working control, its named states and the code that makes it.
- **Package version**: the state of the library in one Nota release, with a list of what changed in the library.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Comparing Nota's main screens before and after the move finds no unintended difference in any of the four themes.
- **SC-002**: Every existing automatic check of Nota passes after each step of the move.
- **SC-003**: Every shared control exists once in the repository.
- **SC-004**: 100% of public controls have an example in the Showcase.
- **SC-005**: A developer who has not seen the library before gets a themed, working knob into an empty app within 10 minutes, using only the README.
- **SC-006**: Someone who knows a control's name reaches its example within 10 seconds of opening the page list.
- **SC-007**: Every Showcase page opens without errors on Windows, macOS, Linux, in four browsers, on an Android emulator and on an iOS simulator.
- **SC-008**: Nota builds on a machine without web, Android or iOS tools.
- **SC-009**: Playback and editing in Nota are as smooth as before under the same workload.

## Assumptions

- **Licence**: asking the authors runs beside the work and blocks only the public package. Nota itself stays AGPL-3.0-only. The project's licensing rules get an exception for the library before it moves to MIT, and new contributions to the library are then accepted under MIT.
- **Order**: the library first, then the Showcase for desktop and web, then Android and iOS, then the package. Each part is useful without the next.
- **Issue #1247**: its plan keeps today's production assemblies. Before any control moves, that plan and the architecture checks are updated to allow the library. When both touch the same file, the change already in review goes first.
- **Controls near the line**: `KeyPicker`, `CurveCell`, `RuleSection` and `ParamPickerPanel` are judged by the definition in Terms during planning. A control in doubt stays in Nota, since adding one later is easy and removing a public one is not.
- **Language**: the Showcase is in English. Text inside controls can be replaced by the app that uses them.
- **Release**: a failed Showcase or package build holds back the Showcase and the package, not Nota itself. A Nota release that did not change the library still gets a package, so the versions stay the same.
- **Publishing**: a maintainer owns the package account and its key. Putting the web Showcase on Nota's website is done when a maintainer decides.
- **iOS** is checked on a simulator. Running on a phone needs an Apple developer account and is not required.

## Out of Scope

- Redesigning a control or adding a new kind of control
- Full touch support: larger touch areas and touch-only gestures
- Device views, and anything that needs the engine
- App stores
- Moving Nota itself to the web or phones

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] New dependencies for the web, Android and iOS Showcase: licence checked, AGPL-compatible, `LICENSES/third-party.md` rows planned
- [x] Audio thread: no impact, no native change
- [x] C ABI: no change; the library does not reach the engine
- [x] Smoke test: checks that read theme and control files by path follow the move
- [x] `CHANGELOG.md` `[Unreleased]` entry planned; `FEATURES.md` updated for the Showcase and the package
- [x] `ARCHITECTURE.md`, `BUILD.md`, `DESIGN.md`, the `nota-design` skill and `scripts/design-html.py` name the new locations
- [x] UI follows `DESIGN.md` and the agreed mockup
