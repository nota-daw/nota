# Implementation Plan: Browser panel side

**Branch**: `develop` (direct commit per AGENTS.md) | **Date**: 2026-12-18 | **Spec**: [spec.md](spec.md) | **Issue**: [nota-daw/nota#624](https://github.com/nota-daw/nota/issues/624)

**Input**: Feature specification from `specs/139-browser-side/spec.md`

## Summary

A new **Browser** section (Left / Right cards) in Settings → Layout — the page specs/138
already gathered for window-layout choices — moves the browser panel between the window's
left and right in `BodyGrid` without re-parenting anything: the browser, its splitter and
the main view swap grid columns and the column geometry (width, min, max, seam margins) is
re-authored by `BodyLayout`, which already owns the browser column. The choice is a new app
setting (`BrowserSide`, default **Left** = today's behaviour); anything unrecognised reads
as Left. The Layout page's preview diagram learns the browser side. The issue's note-names
half already ships as the existing "Label every note in the piano roll" option (#407,
default off = old behaviour) and is only verified here, not rebuilt. See [research.md](research.md).

## Nota: Read Before Planning

- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill: flat grey shell,
  picked = soft accent tint, sentence-case labels, Geist, four colour themes. The new section
  reuses the existing `ChoiceCards` pattern — no new visual language.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md).

## Technical Context

**Language/Version**: C# / .NET 10 (managed app only)

**Primary Dependencies**: Avalonia, CommunityToolkit.Mvvm (both already used). No new dependency.

**Storage**: the app settings file (`Settings`, System.Text.Json, enums stored as numbers). One
new property, `Settings.BrowserSide` (`BrowserSide { Left = 0, Right = 1 }`); files written by
older versions carry no value and deserialize to the default Left.

**Audio-Thread Impact**: None — UI and preferences only; no engine call is added.

**Testing**: xUnit in `tests/Nota.UnitTests` (view model + schematic geometry), the headless
`tests/Nota.ModularUiTest/LayoutChecks.cs` (cards write once, the real main window moves the
browser), the localization smoke check (new `Loc.T` keys exist in `en.json` and are used), and
`scripts/build.sh` (smoke test) before any PR.

**Target Platform**: macOS, Windows, Linux desktop.

**Project Type**: desktop app.

**Performance Goals**: switching the side re-lays the window in the same frame as the click;
the preview is a handful of rectangles redrawn on change only.

**Constraints**: no re-parenting of the browser, its splitter or the main view (specs/138:
re-hosting drops pending layout entries); fold state, last-tab memory, dragged width, Detail
maximise and pop-out keep working; `MainWindow.Assistant.cs`'s `FitAssistant` measures the
browser column and must not keep assuming it is column 0.

**Scale/Scope**: 1 new enum + 1 setting property, one new Preferences section, edits to
`BodyLayout` / `LayoutViewModel` / `LayoutSchematic` / `LayoutPreview` / `LayoutSection`,
one measure fix in `MainWindow.Assistant.cs`, localization keys, tests, docs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status |
|---|---|
| 0. Issue first | #624, milestone 0.63.2 — referenced in the spec and the commit |
| I. Real-time audio safety | Not touched |
| II. Boundary discipline | Managed UI only; no `nota_*` import; settings stay in `Nota.Application`, view model + schematic in `Nota.Presentation`, controls in `Nota.App` |
| III. Licensing | New source files (none expected — edits only) carry the SPDX header; no dependency |
| IV. Verification gate | `scripts/build.sh` + unit + headless UI + localization checks |
| V. One logical change | One change for #624's browser side |
| VI. Docs in sync | CHANGELOG `[Unreleased]`, FEATURES.md, nota-docs EN + RU (Preferences → Layout, piano-roll note names), screenshots |
| VII. Spec first | This spec |
| VIII. Safety rules | None weakened |
| IX. Native gates | No native code |

Post-design re-check: still passes; no Complexity Tracking entries.

## Project Structure

### Documentation (this feature)

```text
specs/139-browser-side/
├── spec.md
├── plan.md            # this file
├── research.md        # decisions D1–D7
├── data-model.md      # setting, view model, schematic
├── quickstart.md      # manual + automated validation
├── contracts/
│   └── ui-contract.md # the Layout page and main-window behaviour (B1–B7)
├── checklists/
│   └── requirements.md
└── tasks.md           # /speckit-tasks
```

### Source Code (repository root)

```text
src/managed/Nota.Application/
├── Settings.cs                        # + enum BrowserSide { Left, Right }, + Settings.BrowserSide,
│                                      #   + BrowserSides.Of resolution helper (DetailPlacements pattern)
└── Localization/en.json               # + preferences.layout.browser, preferences.layout.browser_caption

src/managed/Nota.Presentation/Preferences/
├── LayoutViewModel.cs                 # + BrowserSide property, + ChooseBrowserSide, refresh
├── LayoutSchematic.cs                 # Blocks() takes the browser side; browser block moves right
└── (LayoutBlock.Browser already exists — the preview highlight uses it)

src/managed/Nota.App/
├── Shell/BodyLayout.cs                # owns the side: column swap, column geometry, seam +
│                                      #   splitter margins, span logic keyed off the browser column,
│                                      #   BrowserColumnWidth accessor for FitAssistant
├── Features/Preferences/LayoutSection.cs  # + Browser section (ChoiceCards Left/Right), preview call
├── Features/Preferences/LayoutPreview.cs  # Show() takes the browser side
└── MainWindow.Assistant.cs            # FitAssistant measures the browser's column, not column 0

tests/
├── Nota.UnitTests/Preferences/LayoutTests.cs        # + side defaults, write-once, external refresh,
│                                                     #   schematic geometry (both sides × placements)
└── Nota.ModularUiTest/LayoutChecks.cs               # + browser cards flow, + window side checks,
                                                      #   + piano-roll label option verification (FR-009)
```

**Structure Decision**: same layered split as specs/138 — the setting and its resolution in
`Nota.Application`, the view model and the pure preview geometry in `Nota.Presentation`, the
controls and the window plumbing in `Nota.App`. `BodyLayout` stays the single owner of the
browser column's geometry; the Preferences page only writes the setting.

## Complexity Tracking

None — no Constitution Check violations.