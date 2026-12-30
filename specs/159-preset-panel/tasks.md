# Tasks: Preset panel for device cards

**Input**: [spec.md](spec.md), [plan.md](plan.md), [mockup.html](mockup.html)

## Phase 1: Foundation

- [X] T001 `PresetList` in `src/managed/Nota.Application/Presets/` with unit tests
- [X] T002 `PresetInfo` kind and plug-in id; `PresetLibrary` keeps unchanged files
- [X] T003 `IPresetStore`: apply a file to a device in place, and `Snapshot`

## Phase 2: Try and find presets (US1, US2)

- [X] T004 [US1] `DevicePresets` taken out of `DeviceChainView.Shell.cs`
- [X] T005 [US1] [US2] `PresetPanel`: list, categories, search, keys, small list
- [X] T006 [US1] Header field, small-card key and device window open the panel
- [X] T007 [US1] `ChainPresets` taken out of `RackCardView`; rack chain windows open the panel
- [X] T008 [US1] "Back to …"

## Phase 3: Own presets and favorites (US3, US4)

- [X] T009 [US3] My presets and "Save as…"
- [X] T010 [US4] Stars and Favorites

## Phase 4: Finish

- [X] T011 Window checks `PresetPanelChecks.cs`, run by the three build scripts
- [X] T012 `CHANGELOG.md`, `FEATURES.md`, `DESIGN.md`, Preferences → Shortcuts, review inventory
- [X] T013 User docs EN and RU in `nota-docs`
- [ ] T014 Managed build, unit tests, window checks, smoke test, architecture check
- [X] T015 Screenshots, dark and light, beside the mockup

**Order**: Phase 1 first. Phase 3 builds on Phase 2.
