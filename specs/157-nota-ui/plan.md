# Implementation Plan: Nota.UI library and Showcase

**Branch**: `feat/157-nota-ui` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

## Summary

Move Nota's theme and shared controls into a library that knows nothing about Nota, and show them in a gallery app. The work lands as a series of pull requests. Each moves one group, keeps Nota working and adds the moved controls to the Showcase.

Two assemblies carry the library. `Nota.UI.Core` holds the theme file rules, accent maths and corner scale without Avalonia, because `Nota.Application` and `Nota.Mcp` use them. `Nota.UI` holds everything that draws. Both ship in the one `Nota.UI` package.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: Avalonia 12.2.2 and Avalonia.Themes.Fluent, already used. The Showcase adds Avalonia.Desktop, later Avalonia.Browser, Avalonia.Android and Avalonia.iOS (MIT).

**Storage**: none in the library. Nota keeps its settings and themes folder.

**Audio-Thread Impact**: none. UI-only change, no native code.

**Testing**: smoke test design checks, `Nota.ModularUiTest`, `Nota.UnitTests`, `Nota.ArchitectureTests`, and a new headless `Nota.UI.Showcase.Tests`

**Target Platform**: Windows, macOS, Linux; Showcase also browser, Android, iOS

**Project Type**: desktop app plus library

**Performance Goals**: no extra work per frame in Nota. Palette brushes stay single long-lived objects.

**Constraints**: Nota looks and behaves the same. `Nota.sln` builds without web or mobile tools.

**Scale/Scope**: about 40 controls and 2,800 lines of theme code, 15 Showcase pages

## Constitution Check

| Principle | Result |
|---|---|
| 0 Issue first | Pass: the issue is open and linked from the spec |
| I Audio safety, II Boundary, IX Native gates | Pass: no native change; the library cannot reference the engine |
| III Licensing | Pass: AGPL headers on every file; no public package before FR-025 is met |
| IV Verification gate | Pass: `scripts/build-win.ps1` before each pull request |
| V One logical change per pull request | Pass: one group per pull request, see below |
| VI Docs in sync | Pass: ARCHITECTURE, BUILD, DESIGN, the design skill, FEATURES and CHANGELOG are tasks |
| VII Mockup first | Pass: [mockup.html](mockup.html) agreed |

Checked again after the design: no violations.

## Project Structure

```text
src/managed/
├── Nota.UI.Core/          # no Avalonia: theme file, corner scale, accent, library texts
├── Nota.UI/               # Avalonia: Theme/, Controls/, fonts, NotaTheme
├── Nota.App/              # keeps looks, user themes, accent settings, device views
└── Nota.Application/      # references Nota.UI.Core
showcase/
├── Nota.UI.Showcase.sln
├── Nota.UI.Showcase/          # pages and examples, no platform code
├── Nota.UI.Showcase.Desktop/  # later: .Browser, .Android, .iOS
└── Nota.UI.Showcase.Tests/    # coverage, isolation and page checks
```

**Structure Decision**: the library lives beside the other managed projects and is in `Nota.sln`. The Showcase has its own solution and folder, so `Nota.sln` never loads it.

## Delivery

| Pull request | Moves or adds |
|---|---|
| 1 Foundation | Both assemblies, themes, fonts, geometry, text, icons, menu styles, switches, search field, scroll bar; desktop Showcase with the guideline pages and these controls; coverage and isolation checks |
| 2 Value controls | Value entry, drag, knobs, sliders, faders, pan, number box |
| 3 Meters, menus, graphs | Meters, menu builder, colour picker, rule section, graph base |
| 4 Web and package | Browser Showcase, `Nota.UI` package, release workflow |
| 5 Phones | Android and iOS Showcase |

## Complexity Tracking

| Violation | Why needed | Simpler alternative rejected because |
|---|---|---|
| Two library assemblies | `Nota.Application` must not reference Avalonia, and it checks theme files for MCP | One assembly would need a second copy of the theme rules, which SC-003 forbids |
