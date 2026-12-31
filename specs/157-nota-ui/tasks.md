# Tasks: Nota.UI library and Showcase

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/public-api.md](contracts/public-api.md)

Each phase after the setup is one pull request (plan § Delivery). A phase starts when the one before it is merged.

## Phase 1: Setup

- [x] T001 Allow the library in the #1247 plan (`specs/128-avalonia-ui-refactor/plan.md`) and its rules (`specs/128-avalonia-ui-refactor/contracts/quality.md`)
- [x] T002 Record Nota as it is: build, smoke test, headless checks, and pictures of the main screens in four themes and the classic look
- [x] T003 Create `src/managed/Nota.UI.Core/Nota.UI.Core.csproj` and `src/managed/Nota.UI/Nota.UI.csproj`, add both to `Nota.sln`

## Phase 2: Pull request 1, foundation (US1, US2)

**Goal**: Nota draws its theme, fonts, icons and first controls from the library, and the desktop Showcase shows them.

**Independent test**: every Nota check passes, the pictures match, and the Showcase opens each page.

- [x] T004 [US1] Move theme file rules, corner scale, accent maths and text steps to `src/managed/Nota.UI.Core/`; keep settings code in `src/managed/Nota.Application/`
- [x] T005 [US1] Add `src/managed/Nota.UI.Core/UiText.cs` with the library's English; point it at `Loc` in `src/managed/Nota.App/App.axaml.cs`
- [x] T006 [US1] Move palette, themes, fonts, geometry, depth, text, numbers, skin and `NotaTheme.axaml` to `src/managed/Nota.UI/Theme/`
- [x] T007 [US1] Split wearing a theme (library) from choosing one (`src/managed/Nota.App/Theme/NotaThemeService.cs`)
- [x] T008 [US1] Move `Glyph`, `StrokeIcon`, `SwitchTrack`, `ToggleSwitch`, `SearchField`, `ThinScrollBar`, `PickedCell` and the menu panel to `src/managed/Nota.UI/Controls/`
- [x] T009 [US1] Add `src/managed/Nota.UI/Controls/ControlMark.cs`; Nota paints automation marks through it
- [x] T010 [US1] Give the moved controls their public form and comments (contracts/public-api.md)
- [x] T011 [US1] Teach `tests/Nota.ArchitectureTests` the two assemblies and the rule that they reference no Nota project; record the moves in `Inventory/`
- [x] T012 [US1] Point `tests/Nota.SmokeTest`, `scripts/design-html.py`, `src/web/remote` and `release-notes/poster` at the new paths; compare library English with `en.json`
- [x] T013 [US2] Add `src/managed/Nota.UI/NotaTheme.cs`: theme, accent, text size, theme file with named mistakes
- [x] T014 [US2] Create `showcase/Nota.UI.Showcase.sln`, `Nota.UI.Showcase/` and `Nota.UI.Showcase.Desktop/` with the shell from the mockup: page list, search, theme, text size, narrow layout
- [x] T015 [US2] Add the guideline pages and the pages for the moved controls in `showcase/Nota.UI.Showcase/Pages/`
- [x] T016 [US2] Add `showcase/Nota.UI.Showcase.Tests/`: every public control has an example, no Nota reference, every page opens in every theme
- [x] T017 Run the Showcase tests in `.github/workflows/` when the library or the Showcase changes
- [x] T018 Update `ARCHITECTURE.md`, `BUILD.md`, `DESIGN.md`, `CHANGELOG.md`, `FEATURES.md` and `.claude/skills/nota-design/SKILL.md`, then `scripts/sync-agent-skills.sh`
- [x] T019 Compare the pictures with T002 and run `scripts/build-win.ps1`

## Phase 3: Pull request 2, value controls (US1, US2)

- [x] T020 [US1] Move value entry, drag, grab, hold and text helpers to `src/managed/Nota.UI/Controls/`; keep device-parameter parts in `src/managed/Nota.App/Controls/ParamFields.cs`
- [x] T021 [US1] Move `Knob`, `PanKnob`, `SliderTrack`, `RangeSliderTrack`, `ValueBar`, `VFader`, `MiniFader`, `PanBar`, `PerformWheel`, `DragNumber`, `Inactive` and the mute, solo and arm keys (`TrackMixKey`) and the device segments (`Segments`) with bindable value, range, default, label and change events
- [x] T022 [US2] Add the knob, slider and fader pages, the track buttons, the number box and the device segments in `showcase/Nota.UI.Showcase/Pages/`

## Phase 4: Pull request 3, meters, menus and graphs (US1, US2)

- [x] T023 [US1] Move `MeterBar`, `MeterFader`, `SpectrumFill`; pass levels in, not engine types. `StereoMeter` became part of `MeterBar` in #1247; `GrMeter` is new, since Nota only draws gain reduction inside device views
- [x] T024 [US1] Move the menu builder without Nota's key bindings, `ColourPicker`, `RuleSection`, `NotaGraph` and the filter graph base
- [x] T025 [US2] Add the meter, menu, list and graph pages in `showcase/Nota.UI.Showcase/Pages/`

## Phase 5: Pull request 4, web and package (US3, US4)

- [x] T026 [US3] Add `showcase/Nota.UI.Showcase.Browser/` and check it in four browsers
- [x] T027 [US4] Pack `Nota.UI` with both assemblies, themes, fonts, comments, README and licences; list changes in `src/managed/Nota.UI/CHANGELOG.md`
- [x] T028 [US4] Build the package and the desktop and web Showcase with each release in `.github/workflows/`, and try the package in an empty app
- [ ] T029 [US4] Record the authors' answers on MIT in `src/managed/Nota.UI/LICENSING.md`
- [ ] T032 [US4] Once the licence is settled (T029), add the publishing step: it runs only after a maintainer's approval (FR-023)

## Phase 6: Pull request 5, phones (US5)

- [ ] T030 [US5] Add `showcase/Nota.UI.Showcase.Android/` and open every page on an emulator
- [ ] T031 [US5] Add `showcase/Nota.UI.Showcase.iOS/` and open every page on a simulator; build both with each release

## Dependencies

T001–T003 → phase 2 → phase 3 → phase 4 → phases 5 and 6, which can run side by side. Within phase 2: T004 → T005, T006 → T007, T008 → T009, T010; T013 → T014 → T015 → T016. T011, T012 and T018 can run beside the Showcase tasks.

## Strategy

Phase 2 is the smallest useful result: one source for the theme and a gallery that shows it. Each later pull request adds one group.
