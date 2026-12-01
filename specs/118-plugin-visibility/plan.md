<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation plan

[Approved issue #1140](https://github.com/nota-daw/nota/issues/1140) · [Specification](spec.md)

## Technical context

Use the existing .NET 10 layers, Avalonia controls and JSON settings. Extend the C ABI
with a read-only metadata accessor implemented by the scanner adapter. Keep catalogue
indices and ID lookup available to persistence and engine callers.

## Design

- **Application:** one availability service exposes typed entries and filters new-device
  choices. Persist an ordinal set of disabled IDs and the user order of supported
  format IDs. Rank VST3 first and VST2 second on a fresh install. The preview groups the
  full catalogue, then ranks the enabled entries in unambiguous groups. Recompute and
  compare the actions at confirmation. Commit the entire set with one settings save.
- **Presentation:** rebuild the browser's plug-in rows and notify the palette when
  availability changes. Filter replace, rack, recent and MCP choices. Resolve rendered
  choices by stable ID when inserting, because a scanner can shift catalogue indices.
- **Settings:** a virtualized table with visually distinct checkboxes, rank controls
  and a bounded review list with confirm and cancel. Refresh the table after scans
  from any entry point, and use the existing theme, localization and Settings layout.
  Disable Avalonia scroll chaining in the shared table builder so reaching either
  edge keeps the Settings page in place.
- **Compatibility:** the unfiltered catalogue continues serving projects, device
  presets, existing instance metadata, clipboard and native restoration.

## Constitution check

Issue approved, no new dependencies. New source has AGPL headers. All reads, writes and
decisions run on application/control paths outside the audio thread. The additive
metadata accessor uses the pure C ABI and the scanner's existing descriptor read.
Verify the native format, strict build and header gates, then run managed smoke tests.
