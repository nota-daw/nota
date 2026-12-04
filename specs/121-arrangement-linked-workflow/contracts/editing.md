# Editing contracts

- A track zoom uses original track heights and a single positive ratio for one gesture. Vertical scroll keeps the same track-local point at the pointer until the scroller reaches a bound.
- Duplicate placement accepts a block of existing instance identities and compatible destination tracks and start times. A successful independent copy creates new instance and source identities. A successful linked copy creates only new instance identities. Invalid placement leaves the pre-edit snapshot intact.
- Set loop region, duration and offset operations validate all ranges and preserve individual instance properties. Project edits expose one undo entry per completed user gesture.
- Shared edits replace one immutable source snapshot and reach playback, both clip editors and all Arrangement previews.
- Existing persisted projects with absent loop or source fields keep their current playback and editing semantics.

## Source-local playback

- Calculate the source position as `loopStart + floorMod(offset + instanceBeat, loopEnd - loopStart)`. Interpret `offset` relative to `loopStart`. Clamp the arrangement interval independently of the loop interval.
- An occurrence covers the half-open interval from its wrap point to the next wrap or the instance end, whichever comes first. A slipped or trimmed instance can start inside an occurrence, so both its first and last occurrences can be partial.
- Trimming an instance at its left edge advances its offset by the elapsed instance beats and keeps the source range. Duplicating an instance retains its offset. An independent duplicate can share immutable storage until its first source edit.
- Resolve both loop ends and note-off boundaries through the transport. Clip-boundary, wrap, seek and stop processing release voices that would otherwise outlive their occurrence. Audio reads use source coordinates within the current occurrence, including during a crossfade.
