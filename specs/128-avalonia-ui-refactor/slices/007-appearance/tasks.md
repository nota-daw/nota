# Tasks · Keep Appearance preferences synchronized

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [X] T001 [P] [US1] Test header side and menu visibility with a counting fake in `tests/Nota.UnitTests/Preferences/AppearanceTests.cs`. Expect write counts 0, 0, 1, 0, 0 for open, repeat, change, close and reopen. Test external refresh and duplicate attachment.
- [X] T002 [P] [US1] Record the five construction sites, theme preview and menu platform behavior in `specs/128-avalonia-ui-refactor/evidence/preferences.md` before replacing the pickers.
- [X] T003 [US1] Create `src/managed/Nota.Presentation/Preferences/AppearanceViewModel.cs` with explicit settings input and one active subscription. “External refresh never writes. Reattach re-reads current state.” Compare user choices to persisted values.
- [X] T004 [US1] Replace duplicated picker synchronization in `src/managed/Nota.App/PreferencesWindow.cs` with `src/managed/Nota.App/Features/Preferences/AppearanceSection.cs`. Preserve the macOS menu capability check, localized labels and live theme updates.
- [X] T005 [US1] Migrate `src/managed/Nota.App/MainWindow.Menu.cs`, `src/managed/Nota.App/MainWindow.Commands.cs`, `src/managed/Nota.App/MainWindow.Downloads.cs`, `src/managed/Nota.App/MainWindow.Welcome.cs` and `src/managed/Nota.App/Skins/SkinPreviewRenderer.cs` to the same section creation path.
- [X] T006 [US1] Remove the ignored argument in `src/managed/Nota.App/PreferencesWindow.cs` and retire `src/managed/Nota.Presentation/ViewModels/SettingsViewModel.cs` after checking all consumers. Keep serialized toolbar keys compatible.
- [X] T007 [US1] Verify A1–A2, external updates, repeated attach/detach and skin preview. Record platform results in `specs/128-avalonia-ui-refactor/evidence/preferences.md`.

## Phase 2 · Review

- [X] T008 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.

## Phase 3: Convergence

- [X] T009 Render Settings → Appearance headlessly on the base and the candidate, compare the captures and record the skin preview path in `specs/128-avalonia-ui-refactor/evidence/preferences.md` per T007 (partial)
- [X] T010 Record why `specs/071-multiple-cc-lanes/validation/Program.cs` changed outside the review boundary in `specs/128-avalonia-ui-refactor/evidence/preferences.md` per plan: review boundary (unrequested)
