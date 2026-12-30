<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Tasks — LV2 hosting (#74)

- [x] T001 Pinned lilv stack as static targets (`cmake/lv2.cmake`), licence rows and notices, Nix list
- [x] T002 Probe bundle: effect, instrument, X11 UI
- [x] T003 Scan backend and catalog handling of multi-plug-in bundles
- [x] T004 Host backend: audio, MIDI, transport, latency, worker
- [x] T005 Parameters and state
- [x] T006 X11 editor
- [x] T007 LV2 tests, run stand-alone, plain and with ASan/UBSan
- [x] T008 App format priority, device card, CHANGELOG, FEATURES, README, BUILD, ARCHITECTURE
- [ ] T009 Full Linux build gate (`scripts/build-linux.sh`), including existing suites and smoke test
- [ ] T010 LV2 case in the smoke test (hosted project save and reload)
- [ ] T011 Manual check with installed third-party plug-ins and their editors
- [ ] T012 Performance gate
- [ ] T013 User documentation in `nota-docs`
- [x] T014 Build lilv, the scanner and the host on Windows and macOS, with their standard search folders
- [x] T015 Win32 and Cocoa editors, with a test UI for each platform
- [ ] T016 Manual check of third-party plug-ins on Windows
