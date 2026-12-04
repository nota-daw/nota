<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Tasks

## Story 1 — Arrange a song with changing meters

- [x] T001 [US1] Implement and verify bar-indexed region geometry.
- [x] T002 [US1] Publish meter markers through the native authoring graph and C ABI. Integrate undo and old-project defaults.
- [x] T003 [US1] Round-trip markers through managed project persistence.
- [x] T004 [US1] Add the meter track, marker editing, Arrangement ruler and region-aware Arrangement and Piano Roll grids.
- [x] T012 [US1] Update the transport's time-signature display and count-in for the active region.
- [ ] T005 [US1] Verify transitions, seek, loop, visibility and tempo automation.

## Story 2 — Build reusable click patterns

- [x] T006 [US2] Publish per-region click patterns and schedule their subdivisions on the transport clock.
- [x] T007 [US2] Add the Click Pattern and Options popover and reusable click-pattern presets.
- [ ] T008 [US2] Add the Sounds tab, and decode and persist custom click sounds off the audio thread.
  The tab, playback and count-in voices, local settings, and named preset recall are implemented.
  Project and meter-region sound assignments are pending.

## Story 3 — Adjust visual accents independently

- [x] T009 [US3] Edit and render per-region visual accents in both editors.

## Documentation and convergence

- [ ] T010 Update the changelog, feature list, shortcut catalog and bilingual manual.
- [ ] T011 Run platform, project round-trip, theme and smoke verification. Check implementation against all requirements.
