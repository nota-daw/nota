# Tasks: Deactivate tracks

**Input**: [spec.md](spec.md), [plan.md](plan.md), [mockup.html](mockup.html)

## Phase 1: Engine state and silence (US1)

- [ ] T001 Failing engine self-tests: an off track is silent, adds no latency, ignores solo, keeps mute; group chain; undo and redo; batch is one step
- [ ] T002 `Track::active`, setters, batch setter and effective state on publish
- [ ] T003 Skip off tracks in both render paths, the MIDI pre-pass, live MIDI, recording and Session; release held notes
- [ ] T004 Latency: `trackLatency` and the routing plan

## Phase 2: Unloading plug-ins (US1)

- [ ] T005 Failing tests: unload with undo history holding the device, state round trip, quick off and on, off while loading, rack children
- [ ] T006 `Unloaded` state and release / reload in `PluginEffect` and `PluginInstrument`
- [ ] T007 Residency pass on each plug-in service call, with release deferred past in-flight renders; stress it under ASan
- [ ] T008 Devices created on an off track start unloaded

## Phase 3: ABI, library and project (US2)

- [ ] T009 C ABI and `Nota.Engine` members, with smoke tests
- [ ] T010 `TrackDto.Active`: save, load before the loader's next service call, duplicate and copy; old projects open with everything on
- [ ] T011 Export, bounce and freeze with off tracks; refuse while recording or freezing

## Phase 4: App (US2, US3)

- [ ] T012 Failing UI checks: menu, key `0` for clips and for headers, selection, group, power icon
- [ ] T013 Header, clips and lanes; power glyph; loading note
- [ ] T014 Menus, key and command names (EN and RU)
- [ ] T015 Mixer strips, Session columns and slots, inspector
- [ ] T016 Device panel note, **Activate**, and the unloaded plug-in card

## Phase 5: Finish

- [ ] T017 `CHANGELOG.md`, `FEATURES.md`, `DESIGN.md`, Preferences → Shortcuts, user docs EN and RU
- [ ] T018 `clang-format`, `scripts/build-win.ps1`, architecture check, perf gate
- [ ] T019 Measure memory and load before and after (SC-001, SC-002); before / after screenshots, dark and light

**Order**: phases run in sequence; T013–T016 can run in any order after T012.
