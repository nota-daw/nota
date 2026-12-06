# Follow the Arrangement playhead in the Piano Roll

Approved issue [#1204](https://github.com/nota-daw/nota/issues/1204).

- The Transport's Follow Playhead setting also follows the transport position in the docked and detached Piano Roll when editing Arrangement MIDI.
- While recording, the editor follows through empty time beyond the last Arrangement clip, even through silence. Live note reloads and the final refresh on stop preserve the reached view.
- Manual horizontal navigation pauses follow. The existing Follow and Show Playhead actions resume it. Follow leaves the view steady during pointer edits.
- Following moves only the horizontal view. The clip, notes, vertical pitch position, zoom, and Session clip playhead behavior stay intact.
