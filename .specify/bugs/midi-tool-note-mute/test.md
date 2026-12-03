# Verification of MIDI tool mute preservation

- Date 2026-12-02
- Result verified
- [Fix](fix.md)

The `--midi-tool-note-mute` smoke check passed. Span retained mute on both notes and preserved expression and articulation on the resized note. The broader `--articulations` smoke checks and the managed Release build passed.
