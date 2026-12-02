# Fix for the Piano Roll wheel target

- Status applied
- [Assessment](assessment.md)

The Piano Roll remembers the hovered note by clip, absolute beat, pitch and length before flushing a pending draw. It finds that note in the refreshed list before opening the velocity burst. The selection velocity control flushes first and then reads the restored selection.

The merge from develop ports the PR's existing note-mute and trim-envelope changes to the modular engine and preserves both sets of changelog entries.
