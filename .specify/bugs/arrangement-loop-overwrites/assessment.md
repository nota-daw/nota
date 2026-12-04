# Arrangement loop overwrite and handle assessment

Scope [#1162](https://github.com/nota-daw/nota/issues/1162).

- MIDI overwrites use one-shot carves and lose the loop region. Audio overwrites preserve the region but fail to establish its original fade timing. Use the existing loop-aware slice helpers for both remainder paths.
- At low sustain, a release handle can cover the lower-right loop target. Reserve the loop corner and lift the release handle above it when the two targets would intersect.
