# MIDI tools clear note mute

- Scope [#1122](https://github.com/nota-daw/nota/issues/1122)
- Verdict valid
- Source [PR #1125](https://github.com/nota-daw/nota/pull/1125) on GitHub, an allowlisted host

MIDI tool cleanup rebuilds surviving notes and drops their mute state, including notes outside the selection. Copy the original note and normalize only pitch, timing, and velocity. Cover both selected and unselected notes in the existing MIDI tool checks.
