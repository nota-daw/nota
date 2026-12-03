# Linked MIDI repeat transport seam fix

On a transport wrap, scan the source occurrences around the old loop end for releases. Scan the new playhead window separately for normal playback and chase. The old window emits release events only, including notes that cross the seam after MIDI or articulation offsets.

### Inactive clip follow-up

The old window emitted release events even for a deactivated clip. That could silence a live key at the same pitch. Only active looping clips are eligible for the old-window release scan. The regression holds the same pitch live and checks that it stays audible after wrapping.

Deactivating a sounding repeat now uses the existing edit-time release queue. The graph comparison resolves the played occurrence and its shifted note times. Inactive clips are excluded from both snapshots, so they cannot contribute a release on later wraps.
