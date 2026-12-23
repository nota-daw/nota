# Implementation Plan: Layout page in Preferences

**Branch**: `feat/1308-layout-preferences` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md) | **Issue**: [nota-daw/nota#1308](https://github.com/nota-daw/nota/issues/1308)

**Input**: Feature specification from `specs/138-layout-preferences/spec.md`

## Summary

A new **Layout** page in Preferences → General (after Appearance) with a live schematic of
the main window and three sections of selectable cards: **Detail panel** (Bottom / Center),
**Track headers** (Left / Right, moved from Appearance) and **Clip editor panel** (Left /
Right, moved from Editing). The Detail panel placement is a new app-wide setting; the other
two reuse their saved settings unchanged.

Center is done without re-hosting any control: the browser and the main view move into
`BodyGrid` itself (columns `[browser][splitter][*]`), so a placement is only a change of
`Grid.Row/RowSpan/Column/ColumnSpan` on the browser, its splitter and the Mixer / Detail rows.
Bottom keeps today's arrangement exactly. See [research.md](research.md).

## Nota: Read Before Planning

- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill: flat grey shell,
  picked = soft accent tint, sentence-case labels, Geist, four colour themes.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md).

## Technical Context

**Language/Version**: C# / .NET 10 (managed app only)

**Primary Dependencies**: Avalonia, CommunityToolkit.Mvvm (both already used). No new dependency.

**Storage**: the app settings file (`Settings`, System.Text.Json, enums stored as numbers). One
new property, `DetailPanelPlacement`; `ArrangementHeadersRight` and `ClipPanelSide` reused.

**Audio-Thread Impact**: None — UI and preferences only; no engine call is added.

**Testing**: xUnit in `tests/Nota.UnitTests` (view model + schematic geometry), the
architecture inventory in `tests/Nota.ArchitectureTests`, `scripts/build.sh` smoke test, and a
manual / headless-screenshot pass of every placement × header side in the four themes.

**Target Platform**: macOS, Windows, Linux desktop.

**Project Type**: desktop app.

**Performance Goals**: switching placement re-lays the window in the same frame as the click;
the preview is a handful of rectangles redrawn on change only.

**Constraints**: no re-parenting of the Detail body, Mixer, browser or main view (re-hosting the
Detail body drops pending layout entries — see `MainWindow.DetailWindow.cs`); existing Detail
height memory (#305, specs/134), fit-to-window, maximise and pop-out keep working.

**Scale/Scope**: ~1 new page, 3 new small types, edits to the main window's body grid.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status |
|---|---|
| 0. Issue first | #1308, milestone 0.63.2 |
| I. Real-time audio safety | Not touched |
| II. Boundary discipline | Managed UI only; no `nota_*` import; settings stay in `Nota.Application`, view model in `Nota.Presentation`, controls in `Nota.App` |
| III. Licensing | New files carry the SPDX header; no dependency |
| IV. Verification gate | `scripts/build.sh` (Windows sibling) + unit + architecture tests |
| V. One logical change | One PR for #1308 |
| VI. Docs in sync | CHANGELOG `[Unreleased]`, FEATURES.md, nota-docs EN + RU Preferences pages and screenshots |
| VII. Spec first | This spec |
| VIII. Safety rules | None weakened |
| IX. Native gates | No native code |

Post-design re-check: still passes; no Complexity Tracking entries.

## Project Structure

### Documentation (this feature)

```text
specs/138-layout-preferences/
├── spec.md
├── plan.md            # this file
├── research.md        # decisions D1–D7
├── data-model.md      # setting, view model, schematic
├── quickstart.md      # manual + automated validation
├── contracts/
│   └── ui-contract.md # the Layout page and main-window behaviour (U1–U9)
└── tasks.md           # /speckit-tasks
```

### Source Code (repository root)

```text
src/managed/Nota.Application/
├── Settings.cs                        # + enum DetailPlacement { Bottom, Center }, + DetailPanelPlacement
└── Localization/en.json               # + preferences.layout*, detail placement and card strings

src/managed/Nota.Presentation/Preferences/
├── LayoutViewModel.cs                 # NEW: placement + header side, write-once, Attach/Detach, Highlight
├── LayoutSchematic.cs                 # NEW: pure geometry of the preview blocks
└── AppearanceViewModel.cs             # − HeadersRight / ChooseHeadersRight

src/managed/Nota.App/
├── Features/Preferences/
│   ├── LayoutSection.cs               # NEW: builds the page (preview + three card sections)
│   ├── LayoutPreview.cs               # NEW: draws LayoutSchematic blocks with theme brushes
│   ├── ChoiceCards.cs                 # NEW: a row of selectable title + description cards
│   └── AppearanceSection.cs           # − track-header picker
├── PreferencesWindow.cs               # + Page "Layout" in General, + "Layout" => LayoutPane()
├── PreferencesWindow.Editing.cs       # − Clip editor section (ClipPanelChoice moves to LayoutSection)
├── MainWindow.axaml                   # BrowserGrid folded into BodyGrid (columns browser|splitter|*)
├── MainWindow.Detail.cs               # LayoutBottomPanels places spans by placement; maximise
├── MainWindow.Browser.cs              # column refs → BodyGrid.ColumnDefinitions[0]
├── MainWindow.Assistant.cs            # column ref → BodyGrid.ColumnDefinitions[0]
├── MainWindow.axaml.cs                # apply placement at start and on Settings.Changed
└── (app styles axaml)                 # + "choice-card" style

tests/Nota.UnitTests/Preferences/
├── LayoutTests.cs                     # NEW: view model + schematic
└── AppearanceTests.cs                 # header-side cases move to LayoutTests

tests/Nota.ArchitectureTests/Inventory/preferences.tsv   # rows for the new/moved types
```

**Structure Decision**: follow the specs/128 split already used by Appearance — a
`Nota.Presentation` view model that owns save/refresh, a `Nota.App/Features/Preferences`
builder for the controls, and the `PreferencesWindow` page list only routes to it.

## Complexity Tracking

None.
