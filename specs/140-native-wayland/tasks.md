# Tasks for #978

## Phase 1 Dependencies
- [x] T001 Align Avalonia in src/managed/Nota.App and tests, update LICENSES/third-party.md and nix/nuget-deps.json.

## Phase 2 Linux startup
- [x] T002 [US1] Prefer Wayland with fallback in src/managed/Nota.App/GraphicsStartup.cs.
- [x] T003 [US2] Preserve rendering choices in src/managed/Nota.App/GraphicsStartup.cs and test in tests/Nota.ModularUiTest.

## Phase 3 Verification
- [x] T004 Update CHANGELOG.md and graphics documentation.
- [x] T005 Run Release, architecture, smoke and UI checks.
- [x] T006 Record Linux backend and decoration results in quickstart.md for both Plasma sessions.

## Phase 4: Convergence
- [ ] T007 [US2] Repeat the checks in specs/140-native-wayland/quickstart.md on a full Plasma desktop with a matching development engine. Check first-launch X11 clipping separately from the reported missing buttons.
