<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# MiniLab 3 tasks

## Setup
- [x] T001 Record USB names and published control assignments in research.md.

## US1 and US2
- [x] T002 [US1] Test matching, CC order and note passthrough in tests/Nota.UnitTests/MiniLabTests.cs.
- [x] T003 [US1] Add arturia.minilab-3.json under src/managed/Nota.App/Controllers/Profiles.
- [x] T004 [US2] Test isolated MCU routing and add arturia.minilab-3-mcu.json to that directory.

## Verification
- [x] T005 Update FEATURES.md and CHANGELOG.md and run managed checks after both profiles.
- [ ] T006 Run the hardware matrix in quickstart.md and record observed feedback.
- [x] T007 Resolve the observed Windows MCU output naming mismatch in ControllerService and test duplicate ports.
- [x] T008 Filter mirrored MiniLab faders in ProtocolSurface and replay captured events against the routing rule.
- [x] T009 Map CC 28 and 29 to jog and track navigation and test both directions.
- [x] T010 [US3] Resolve the named and numbered MiniLab ports, including mismatched Windows suffixes.
- [x] T011 [US3] Drive temporary pad colors from controller feedback and restore neutral colors on release.
- [x] T012 [US3] Test state transitions, port isolation, retries and live output. Update feature and setup notes.
- [x] T013 [US4] Encode two-line display messages, connection lifecycle and timing in Nota.Application with unit tests.
- [x] T014 [US4] Connect display updates to controller focus and parameter readback in Nota.App.
- [x] T015 [US4] Verify output and update setup notes, FEATURES.md and CHANGELOG.md.
