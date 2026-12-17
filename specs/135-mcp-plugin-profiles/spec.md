<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Plug-in profiles for existing MCP tools

Issue [#1171](https://github.com/nota-daw/nota/issues/1171), item 1.

As an MCP user I can page through hosted controls, see which controls have
verified names and edit those names without learning a tool family per synth.

- Existing calls retain the complete array, its four fields and index writes.
- Optional offset and limit apply after category filtering. A page retains
  the original host indexes. An unknown plug-in still supports generic reads.
- An explicit details request includes display text, category and whether a
  named edit is supported. Names require a matched profile, unique live ID
  and exact live label. Refuse conflicting selectors and stale slots.
- Keep the existing undo path. Never edit opaque plug-in state.

The first profile uses the Serum 2 instrument identifiers reported by
[PR #1168](https://github.com/nota-daw/nota/pull/1168). Exclude Serum 2 FX.
No changes to that PR, user tools or the audio engine are required.
