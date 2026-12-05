# Linked MIDI repeat transport seam assessment

- Scope [#1162](https://github.com/nota-daw/nota/issues/1162)
- Review [PR #1164](https://github.com/nota-daw/nota/pull/1164#discussion_r4789456305)

The repeat scan follows the new playhead after a transport wrap. When the old loop end lies in a later repeat, its held note can miss the seam release. The regression reproduces a note that continues into the silent start of the next transport pass.

### Deactivation during playback

A repeating clip that has already started a note needs to release it when deactivated. The edit-time release scan only considered the source notes in the first occurrence and included inactive clips in its comparison. Resolve the active occurrences near the playhead before comparing the old and edited snapshots.
