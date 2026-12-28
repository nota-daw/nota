# Tasks: Volume fader taper

**Input**: [spec.md](spec.md), [plan.md](plan.md)

- [x] T001 Merge `develop` with #1520
- [x] T002 [US1] [US2] UI checks in `tests/Nota.ModularUiTest`: positions, drags, fine drags near silence, following a fade, linear sends; see them fail first
- [x] T003 [US2] `Controls/FaderScale.cs` with the cube law, moved out of `StereoMapView.cs`
- [x] T004 [US1] The volume scale in `MiniFader`; use it in the track headers, footer rows, Session mixer and Master fader
- [x] T005 [US2] `VFader` on `FaderScale`
- [x] T006 [US3] The refreshers follow by position
- [x] T007 `DESIGN.md` § Slider, CHANGELOG, FEATURES.md, architecture inventory; user docs EN + RU if they describe the scale
- [x] T010 [US2] `Controls/FaderMarks.cs`: the Mixer's marks on the fader's scale (FR-008), with UI checks and the mockup
- [ ] T008 `scripts/build-win.ps1` and the architecture check on the changed files
- [x] T009 Before / after screenshots: headers, Session mixer, Mixer, Stereo Map, dark and light
