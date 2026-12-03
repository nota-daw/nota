# Linked MIDI repeat transport seam fix

On a transport wrap, scan the source occurrences around the old loop end for releases. Scan the new playhead window separately for normal playback and chase. The old window emits release events only, including notes that cross the seam after MIDI or articulation offsets.
