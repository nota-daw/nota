# Arrangement MIDI clip stretch

Approved issue [#1199](https://github.com/nota-daw/nota/issues/1199).

- Alt/Option-drag either Arrangement MIDI clip edge to scale the grabbed clip around the opposite edge. Ordinary trim, loop handles, and body gestures keep their existing behavior.
- The dragged edge follows Arrangement snapping. The clip and its notes preview the result while dragging. Release commits one undoable edit, and cancel restores the original view.
- Clip-local note starts, note lengths, controller and envelope positions, and note-relative expression timing scale with the clip. Other musical values stay the same.
- Arrangement-looped clips and clips with linked sources report why they cannot stretch. Group-linked tracks and a multi-selection do not apply the edit to other clips.
