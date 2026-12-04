# Research decisions

- Arrangement already stores custom track height by track ID and coalesces row relayout per frame. Proportional zoom can use those paths with a fixed pointer anchor, without touching engine state.
- Arrangement currently Ctrl-clicks to toggle clips and Shift-drags a time range. Decide modified clip-body drags after the existing movement threshold so clicks and Shift-only drags still behave normally.
- Alt currently bypasses snap during move or trim. A clip-body press with Alt can arm slip editing, while adding Alt after arming a normal drag can keep bypassing snap.
- Arrangement audio ADSR claims the top-right corner before right-edge trim. Keep its precedence. Add bottom-right looping and use the same classification for hover and press. At small sizes keep an accessible trim area between both corners.
- Existing clipboard block copies carry audio and MIDI clip properties. Reuse their snapshot and clone behavior for placement but avoid overwriting the user's clipboard. A single drop must be validated and committed as one block.
- Expanding notes or audio into materialized repeats would make source updates, offsets, persistence and long repeats costly. Linked instances should instead resolve the immutable source for each snapshot and represent repeats as ranges.

## Source-identity integration points

- MIDI source edits enter through the note, live-note, controller and expression operations in ClipPersistenceOps and the corresponding editor calls. A shared edit must replace the immutable data once per edit while keeping the per-instance clip properties separate. Trim, split and resize paths currently mutate note timing, so shared and unique edits must take explicit routes before linked trimming can ship.
- Audio content capture and restore already use AudioClipState and the project sample table. Preserve the sample reference and shared source edits through that path. Keep gain, pitch, amplitude shape and the played instance range in instance state.
- Arrangement clip slots are mutable list indices. They are suitable for a request against the current graph, while persistence and shared source lookup require identities that survive index changes caused by trim, delete, undo and reopen.
- Model source-local coordinates consistently before adding the loop drag. Use the same region and phase mapping in the realtime and bounce paths and expose the same boundaries to the UI.
