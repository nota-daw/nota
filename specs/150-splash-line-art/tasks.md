<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Tasks: Splash line art

**Input**: [`spec.md`](spec.md), [`plan.md`](plan.md), [`mockup.html`](mockup.html)

## Foundation

- [x] T001 Replace the scene types in `src/managed/Nota.App/Theme/SplashArt/SplashScene.cs`: lines, inks, fades
- [x] T002 Move the seeded random stream to `SplashRandom.cs`

## User Story 1 - Each release opens with its own line picture

- [x] T003 [US1] Port the eight kinds, the layouts and the fitting to `SplashArtComposer.cs`
- [x] T004 [US1] Port the four gradient shapes to `SplashGround.cs`
- [x] T005 [US1] Draw the scene from the live palette in `SplashArtView.cs`

## User Story 2 - A holiday picture around the New Year

- [x] T006 [US2] Port the fir, baubles, snowflake and garland to `SplashHolidayComposer.cs`
- [x] T007 [US2] Pick them by the local date, 15 December to 10 January

## User Story 3 - The splash stays readable

- [x] T008 [US3] Rework the brand block in `src/managed/Nota.App/SplashWindow.cs`: `BrandMark`, no seam

## Checks and docs

- [x] T009 Rewrite `tests/Nota.SmokeTest/SplashArtTests.cs`: mockup, variety, season, placement, contrast; update the review sheet
- [x] T010 Add `tests/Nota.ModularUiTest/SplashChecks.cs`
- [x] T011 Update `CHANGELOG.md`, `FEATURES.md`, `DESIGN.md`, the architecture inventory
- [x] T012 Compare the port with the mockup on 208 scenes
- [x] T013 Run the Windows build and its checks (render-timing checks miss their budget on this machine, on plain develop too); look at the screenshots
