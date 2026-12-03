# Linked MIDI repeat transport seam assessment

- Scope [#1162](https://github.com/nota-daw/nota/issues/1162)
- Review [PR #1164](https://github.com/nota-daw/nota/pull/1164#discussion_r4789456305)

The repeat scan follows the new playhead after a transport wrap. When the old loop end lies in a later repeat, its held note can miss the seam release. The regression reproduces a note that continues into the silent start of the next transport pass.
