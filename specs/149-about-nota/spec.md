<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# About Nota

**Feature branch** `feat/about-nota` · 2026-12-23 · [#1455](https://github.com/nota-daw/nota/issues/1455)

## Nota context

Desktop UI and packaging. Users need an easy way to check both versions and see who built
Nota. Follow [Design](../../DESIGN.md) and
[Architecture](../../ARCHITECTURE.md). No change to sound, projects or transport controls.

## User scenarios and testing

### US1 · Identify this build (P1)

Open the start screen, then About. The release and engine numbers agree. Copy once
and paste into a report. A denied copy shows a temporary failure and allows a retry.

### US2 · Read credits offline (P1)

Build, disconnect, open Contributors and read through the last name. Switch to
third-party software and back. A new contributor appears on the next build without
editing a list. A build without history still shows licence and library details.

### US3 · Look up a licence (P1)

Open Third-party software, find Avalonia once and read its licence beside its
name. Scroll through the engine, Nota Remote, optional models and build tools
without losing the column headings. The attribution reference stays visible.

### Edge cases

Allow translated labels, long names and large lists.

## Requirements

- FR1. Show Nota branding, both live version strings, the Nota DAW Team and
  contributors copyright notice from #1457 and the licence. Remove
  “Desktop DAW” from About and the launcher. Leave the launch splash unchanged.
- FR2. Copy both labelled numbers in one action with transient success or failure.
- FR3. Keep the decorative wave static in both Studio themes.
- FR4. Show one collapsible section at a time for contributors and library notices.
  Keep long credits readable with bounded scrolling. Omit an unavailable list.
- FR5. Derive distinct human author and co-author names automatically at build
  time from the revision's history. Exclude email addresses and automated identities.
  Keep the generated list out of source control. Generate it with Python and Git,
  even when the phone build is skipped. Require no agent or runtime network access.
- FR6. Merge known aliases under the preferred display name. Order people by
  descending number of distinct commits, then alphabetically within each tie.
  A person gets one credit per commit even if listed as author and co-author.
  Resolve GitHub logins through the project's AUTHORS file when available.
  Keep the spelling exceptions in a readable table at the top of the generator.
- FR7. Show a two-column library and licence table with section headings and
  bounded scrolling. Omit search and counts. Summarise related packages under
  one name when they share a licence. Give exceptions their own rows. Identify
  missing licence information explicitly.

## Success criteria

1. Both Studio themes show both numbers without expansion and copy the same pair.
2. The header stays still when a song plays or the tempo changes.
3. Full release builds include history across platforms. Repeated builds with unchanged
   history give identical credits. Missing history produces no stale names.
4. Both themes show the same families and licences offline. ANGLE is distinct
   from Avalonia. The last row is reachable without resizing the window.

## Assumptions

Use AUTHORS for public names and the alias map for spelling exceptions. Git
history determines who contributed, including people yet to appear in AUTHORS.
A shallow clone cannot determine all contributors, so it gets the no-history state.

## Nota compliance

- [x] No engine, ABI, schema or dependency changes.
- [x] Localised text and theme tokens. Verify desktop architecture and smoke gates.
