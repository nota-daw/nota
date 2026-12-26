# Tasks: Deactivate tracks

**Input**: [spec.md](spec.md), [plan.md](plan.md), [mockup.html](mockup.html)

## Phase 1: Engine state and silence (US1)

- [x] T001 Failing engine self-tests: an off track is silent, adds no latency, ignores solo, keeps mute; group chain; undo and redo; batch is one step
- [x] T002 `Track::active`, setters, batch setter and effective state on publish
- [x] T003 Skip off tracks in both render paths, the MIDI pre-pass, live MIDI, recording and Session; release held notes
- [x] T004 Latency: `trackLatency` and the routing plan

## Phase 2: Unloading plug-ins (US1)

- [x] T005 Failing tests: unload with undo history holding the device, state round trip, quick off and on, off while loading, rack children
- [x] T006 `Unloaded` state and release / reload in `PluginEffect` and `PluginInstrument`
- [x] T007 Residency pass on each plug-in service call, with release deferred past in-flight renders; stress it under ASan
- [x] T008 Devices created on an off track start unloaded

## Phase 3: ABI, library and project (US2)

- [x] T009 C ABI and `Nota.Engine` members, with smoke tests
- [x] T010 `TrackDto.Active`: save, load before the loader's next service call, duplicate and copy; old projects open with everything on
- [x] T011 Export, bounce and freeze with off tracks; refuse while recording or freezing

## Phase 4: App (US2, US3)

- [x] T012 Failing UI checks: menu, key `0` for clips and for headers, selection, group, power icon
- [x] T013 Header, clips and lanes; power glyph; loading note
- [x] T014 Menus, key and command names (EN and RU)
- [x] T015 Mixer strips, Session columns and slots, inspector
- [x] T016 Device panel note, **Activate**, and the unloaded plug-in card

## Phase 5: Finish

- [x] T017 `CHANGELOG.md`, `FEATURES.md`, `DESIGN.md`, Preferences → Shortcuts, user docs EN and RU
- [x] T018 `clang-format`, the steps of `scripts/build-win.ps1` run one by one, architecture check; five timing-only smoke checks fail on the development machine, compared with develop in the pull request
- [x] T019 Measure load before and after (SC-002); before / after screenshots, dark and light
- [ ] T020 Measure the memory a real sampler plug-in frees (SC-001), and shoot the unloaded card and the loading note: needs a machine with a plug-in installed

**Order**: phases run in sequence; T013–T016 can run in any order after T012.
