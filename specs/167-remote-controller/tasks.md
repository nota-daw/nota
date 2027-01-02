# Tasks: Controller screen in Nota Remote

**Input**: [`spec.md`](spec.md), [`plan.md`](plan.md), [`mockup.html`](mockup.html), [`contracts/remote-controller.md`](contracts/remote-controller.md)

## Phase 1: Nota side

- [x] T001 [US1] One touch per knob in `RemoteClient.cs` and `RemoteHub.Apply.cs`
- [x] T002 [US1] Device page, display and lit notes on Controller in `RemoteHub.State.cs`, `RemoteHub.Led.cs` and `RemoteHub.Apply.cs`
- [x] T003 [US5] Wheels and their release in `RemoteWheels.cs`
- [x] T004 [US1] [US5] Smoke tests in `tests/Nota.SmokeTest/RemoteControllerTests.cs`

## Phase 2: Phone page

- [x] T005 [US2] [US4] Layout and surfaces in `lib/controller.ts`, with `test/controller.test.ts`
- [x] T006 [US1] Knob touches by pointer in `lib/knobs.svelte.ts`, used by Macros
- [x] T007 [US1] [US2] [US4] `screens/Controller.svelte` and `components/PlaySurface.svelte`
- [x] T008 [US5] `components/Wheels.svelte`
- [x] T009 [US3] Four tabs, the menu with screens and settings, no menu button in the header
- [x] T010 The stand-in Nota knows the new screen and messages

## Phase 3: Checks and delivery

- [x] T011 Check every size, mode and theme in a browser, with several fingers
- [x] T012 `CHANGELOG.md`, `FEATURES.md`, user docs
- [x] T013 Full build with the smoke test, architecture check
- [x] T014 Screenshots and the pull request
