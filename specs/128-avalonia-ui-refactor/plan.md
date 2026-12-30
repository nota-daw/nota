# Implementation Plan: Avalonia desktop refactoring

**Branch** `refactor/avalonia-ui-1247` · **Date** 2026-12-12 · [Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Clarified specification](spec.md)

## Summary

Start with a repeatable inventory and independent tests. Extract the Detail selection rules first. Preserve what musicians see. Migrate one decision at a time until all desktop features have an identified owner, verification evidence and a disposition. The six named workflows are pilots. The issue stays open through the remaining feature reviews and removal of temporary debt.

## Nota: Read Before Planning

Follow [ARCHITECTURE.md](../../ARCHITECTURE.md), [DESIGN.md](../../DESIGN.md), [CONTRIBUTING.md](../../CONTRIBUTING.md), [BUILD.md](../../BUILD.md) and the [constitution](../../.specify/memory/constitution.md). Preserve the Studio token system, dynamic themes, existing localization keys and the registration order of platform input handlers.

## Technical Context

| Concern | Decision |
|---|---|
| Scope | Desktop on macOS, Windows and Linux. At 8cda905e the review covers 511 tracked C# and AXAML files in 16 areas. |
| Stack | C# / .NET 10, Avalonia 12.1.4, CommunityToolkit.Mvvm 8.4.0, existing DI and compiled bindings. Keep C# controls and AXAML. |
| Storage | Existing settings and .nota format unchanged. Only test policy, reviewed exceptions and review records add repository data. |
| Audio-thread impact | None planned. No native changes, engine callbacks, work on the audio thread or additional polling loops. Keep AR-4/5/6/7/9. |
| Testing | Independent managed unit and architecture executables, existing smoke and headless suites, platform interaction checks. |
| Performance | Preserve frame pacing and dropout counts under a matched workload. Use the [comparison protocol](quickstart.md#performance-comparison) for editor and high-frequency changes. |
| Dependencies | Test-only SDK compiler assemblies. No new runtime packages. Apply license review before introducing any third-party tooling. |

## Constitution Check

| Gate | Before research | After design |
|---|---|---|
| 0, V, VII · issue and scope | #1247 open, five decisions recorded | One logical change per PR. Agree on plan and ordered tasks before production edits. |
| I, II, VIII, IX · safety and boundaries | Managed-only scope | Existing command queue, graph snapshots, time source and ABI unchanged. No native gates waived. |
| III · licensing | Existing stack | Two-line SPDX header for new source. Review tooling dependencies and update the license register where required. |
| IV · verification | Existing smoke route identified | Extend platform build entry points and retain smoke. Run convergence before submission. |
| VI · docs | Existing design and agent guidance reviewed | Update ARCHITECTURE.md and AGENTS.md with the same rules. Record visible fixes in Unreleased and relevant user documentation. |

Both design reviews pass. Runtime verification belongs to the implementation changes. No constitutional exception is requested.

## Project Structure

### Documentation (this feature)

- [Research and measurements](research.md) · [Inventory by review area](inventory.tsv)
- [State ownership](data-model.md) · [Interaction contracts](contracts/workflows.md)
- [Architecture and quality rules](contracts/quality.md) · [Validation guide](quickstart.md)

### Source Code (repository root)

Proposed locations, introduced only as a feature moves.

~~~text
src/managed/
  Nota.App/
    Shell/                  window composition, hosts and subscription lifetimes
    Features/<Area>/        views, visual adapters, input, drawing
    Controls/ Theme/        existing shared presentation primitives
  Nota.Presentation/
    <Area>/                 view models, coordinators, pure screen decisions
  Nota.Application/         reusable editing policies, use cases and ports
  Nota.Infrastructure/      existing engine and persistence adapters
tests/
  Nota.UnitTests/           independent named cases and controlled fakes
  Nota.ArchitectureTests/   reference checks, source metrics, fixtures, policy
  Nota.SmokeTest/           retained end-to-end checks
  Nota.ModularUiTest/       retained Avalonia integration checks
~~~

**Structure decision.** Keep the existing production assemblies. One exception: shared controls and the theme move to `Nota.UI` and `Nota.UI.Core` ([spec 157](../157-nota-ui/spec.md)), one group per pull request, beside this work. Organize changed files by feature. Avoid moving an untouched tree or renaming public types to satisfy a directory convention. A feature has one owner for a decision, even when multiple views consume it. Pure views can remain views.

## Dependency and lifetime design

- **App** translates platform events, owns controls, focus, capture and custom drawing. App.axaml.cs composes services and adapter factories. Move hidden lookups out of feature logic as it is touched. Inject only used collaborators. Keep hot paths free of repeated resolution.
- **Presentation** references Application alone. Screen models own commands and displayed state. Coordinators sequence screens. A pure policy determines each transition. A coordinator may request an effect through an explicit port. It cannot inspect a control, create a routed event or query global services.
- **Application** owns shared business decisions and operation contracts. Keep UI-specific projections in Presentation. Introduce narrower queries or commands where a consumer otherwise needs the whole IAudioEngine. Avoid a blanket interface split.
- **Infrastructure, Mcp and Remote** retain their project boundaries. Concrete wiring stays at composition or named adapters. Keep SDK and device callbacks out of screen state.
- **Ownership** follows the [state model](data-model.md). Remove migrated branches after comparison. Do not run two effectful paths or write settings twice. Keep one active consumer of each subscription, including during pop-out and reattachment.

## Migration sequence

The [delivery map](tasks.md) assigns one independent Spec Kit directory per logical change. Run implementation and convergence with that directory active. Parent requirements are acceptance context, never unfinished work for a child. Run parent convergence only after all packages land. Each row below may span multiple focused PRs. Use Refs #1247 until final acceptance. Do not combine a mechanical move with a behavior fix.

| Stage | Work and dependencies | Exit condition |
|---|---|---|
| 0 · Foundation | Reconcile the seed on develop, record current scenarios, introduce managed suites, fixture checks, comparison baseline and policy docs. | Bootstrap → Report → Enforce per [the CI protocol](contracts/ci.md). Four controlled violations detected. Clean baseline reproducible on three platforms. Required checks active before production migration. |
| 1 · Detail | After 0, record D1–D6. Introduce the decision function, then a thin shell adapter, then retire indirect event dispatch. | All six cases pass independently and in the window. The visible tab and hidden target have one owner. |
| 2 · Browser and Appearance | Independent slices after Detail. Separate search publication from listing. Move the two settings and migrate the five entry points. | B1–B4 and A1–A2 pass, including disposal, external updates and reopen. |
| 3 · Device cards | Independent after Detail. Extract one tab primitive for the two pilot cards. Use their evidence before extending reuse. | T1–T2 pass in all themes, preserving values and undo. |
| 4 · Editors | After Detail and a performance baseline, separate group moves and note stretch in different PRs. Recheck Detail when combining. | G1–G3 pass with matching preview, commit, cancel and undo. Attach playback comparison. |
| 5 · Remaining areas | Apply proven boundaries to each row below. Start unaffected areas after 1. Use the dependencies and path assignments in [the delivery map](tasks.md) and [ownership table](ownership.tsv). Reconcile mixed partial types again after their last slice. | Every path and decision reviewed. Each retained implementation has rationale and evidence. |
| 6 · Closeout | Refresh current branch inventory, resolve remaining findings, validate scoped exceptions, remove migration-only paths and compare all suites. | SC-001–011 satisfied. No temporary debt or unreviewed areas. Convergence reports Converged. |

## Test migration alongside each component

Packages 005–063 own the existing checks for the behavior they touch. Follow the [shared test review](delivery.md#existing-test-review) in the same package, starting with its first characterization. Keep the 63-package sequence. No separate bulk conversion is planned.

| Existing coverage | Destination |
|---|---|
| Deterministic decisions, calculations, view-model state and coordinator sequencing with fake effects | Focused xUnit classes in `tests/Nota.UnitTests` against Application or Presentation. Reuse existing tests and use theories for related inputs. |
| Real engine, rendering, project round trips, end-to-end workflows and timing budgets | Feature-specific suites in `tests/Nota.SmokeTest` with the existing execution order and workload. |
| Avalonia controls, layout, focus, pointer capture, docking and dispatcher behavior | Feature-specific checks in `tests/Nota.ModularUiTest` with the existing headless host, or the existing desktop verification route. |
| Mixed scenarios | Move isolated assertions to xUnit and retain the distinct integration outcome in its original runner. |

Gradually reduce both `Program.cs` files to startup, argument dispatch, shared fixture lifetime, suite orchestration, results and exit status. Extract cohesive scenarios into named files with explicit inputs and cleanup. Reuse the same implementation for full and focused runs where both exist. Preserve ordered setup for stateful flows. Keep native Catch2, performance harnesses and architecture controls in their existing runners.

## Full coverage beyond the pilots

The [inventory](inventory.tsv) is a review index, not a proposed bulk move. Split mixed entries by symbol in the live registry. Review styles, resources, profiles and dependent integrations with the corresponding owner.

| Area | Files | Next ownership boundary and regression check |
|---|---:|---|
| detail | 3 | Editor placement and selection. Check floating and docked hosts. |
| shell | 29 | Separate initialization, menu/command routing, updates, window restore and diagnostics. Verify startup, focus, closing and recovery. |
| projects | 23 | Own open/save, history, recovery, import, export and freeze lifetimes per operation. Check cancel and dirty-state handling. |
| transport | 12 | Keep the 33 ms poll, display-frame playhead, recording preview and autosave separate. Respect engine ownership during render. |
| browser | 9 | Separate library, presets, projects, navigation, filtering, indexing and preview. Preserve expansion and batch updates. |
| preferences | 34 | Migrate remaining audio, MIDI, plug-in, graphics, language and download sections independently. Verify apply versus instant-save semantics. |
| devices | 110 | Separate chain operations, rack paths, parameter binding and card layout. Preserve DeviceInsertService undo, MIDI Learn and refresh disposal. |
| arrangement | 26 | Separate track projection, automation, linked edits, takes and viewport. Verify scroll, selection and group undo. |
| piano | 15 | Separate note selection, expression, lanes, articulation, audition and playback follow. Verify note-off on cancellation. |
| clip | 34 | Separate audio warp, trim, pattern steps, references and shared editing tools. Verify clip identity and timeline alignment. |
| session | 6 | Separate launch and slot state from grid drawing. Check attach/detach and Session-to-Detail routing. |
| mixer | 9 | Separate routing decisions from faders and meter presentation. Verify pop-out ownership and hidden-meter polling. |
| modular | 13 | Separate graph selection, global routing and connection rules from canvas input. Retain global polling checks. |
| input | 31 | Preserve controller → routes → Learn ordering, shortcut focus, gamepad and MIDI cleanup. |
| integrations | 18 | Isolate Assistant, MCP and Remote refresh adapters. Verify disabled startup and one refresh per edit. |
| shared | 139 | Review controls, converters, themes, skins, shared dialogs and formatting. Preserve tokens, keyboard behavior and localization. |

## Complexity Tracking

Adopt [the measured policy](contracts/quality.md). Trigger review above 500 own lines per type, above 20 decision points including the base point, at 20 repeated token lines or on any forbidden edge. Freeze existing findings by identity. Only reductions or reviewed exceptions are allowed. These limits are project choices. A type under the limit can still have multiple responsibilities.

**Measured paths.** Each child touching a high-frequency operation captures its own matched base and candidate before submitting. See [measurement rules](quickstart.md#performance-comparison). The child register names the required workloads. Mixer, transport and Modular are mandatory even when an editor comparison has already passed. After integration repeat the combined playback and Detail selection scenarios.

For each slice first capture the current workflow and its tests. Extract one decision with explicit inputs, switch the adapter, remove the old decision, then compare. If results diverge, revert the isolated slice and preserve its reproduction. Confirmed defects follow FR-010 with a failing test, isolated fix commit and passing result. Keep distinct commit history in the working branch and PR evidence even when the merge is squashed.
