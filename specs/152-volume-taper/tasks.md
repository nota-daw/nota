# Tasks: Volume fader taper

**Input**: [spec.md](spec.md), [plan.md](plan.md)

- [ ] T001 Merge `develop` with #1520
- [ ] T002 [US1] [US2] UI checks in `tests/Nota.ModularUiTest`: positions, drags, fine drags near silence, following a fade, linear sends; see them fail first
- [ ] T003 [US2] `Controls/FaderScale.cs` with the cube law, moved out of `StereoMapView.cs`
- [ ] T004 [US1] The volume scale in `MiniFader`; use it in the track headers, footer rows, Session mixer and Master fader
- [ ] T005 [US2] `VFader` on `FaderScale`
- [ ] T006 [US3] The refreshers follow by position
- [ ] T007 `DESIGN.md` § Slider, CHANGELOG, FEATURES.md, architecture inventory; user docs EN + RU if they describe the scale
- [ ] T008 `scripts/build-win.ps1` and the architecture check on the changed files
- [ ] T009 Before / after screenshots: headers, Session mixer, Mixer, Stereo Map, dark and light
