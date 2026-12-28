<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# About Nota tasks

## Phase 1 · Setup
- [x] T001 Confirm the scope of #1455.

## Phase 2 · Build identification
- [x] T002 [US1] Update AboutWindow.cs, WelcomeWindow.cs and en.json for version copy and credits.
- [x] T003 [US1] Draw a static wave in the AboutWindow.cs header.

## Phase 3 · Contributors
- [x] T004 [US2] Generate and test the embedded credits resource.
- [x] T005 [US2] Embed in Nota.App.csproj, update release.yml and populate the scrollable disclosure.

## Phase 4 · Verification
- [x] T006 Add StartupChecks.cs coverage and update CHANGELOG.md.
- [x] T007 Run the quickstart checks, inspect both themes and verify architecture and localisation.

## Phase 5 · Contributor order
- [x] T008 [US2] Merge aliases and rank by distinct commits.
- [x] T009 [US2] Cover overlapping roles and ties in the generator tests and verify the assembled list.

## Phase 6 · Software licences
- [x] T010 [US3] Group the register by project area and check the NuGet and npm packages.
- [x] T011 [US3] Embed the register and render the two-column disclosure with localised headings.
- [x] T012 [US3] Verify licence pairs, grouping, scrolling and both themes in StartupChecks.cs.

## Phase 7 · Team credits from #1457
- [x] T013 [US1] Keep the team copyright notice and update the headers of new files.
- [x] T014 [US2] Resolve contributor logins with AUTHORS and verify aliases and commit counts.

## Phase 8 · Python generator
- [x] T015 [US2] Run the Python generator from MSBuild and put the aliases at the top of the script.
- [x] T016 [US2] Port the fixtures to unittest and compare the embedded names with the previous generator.
