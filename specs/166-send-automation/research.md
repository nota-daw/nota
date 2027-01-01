# Research: Send automation and Undo

Findings come from reading the code on this branch (`6e257682`). Nothing was built or run.

## R1. How smooth a send lane must be

**Decision**: compute the send gain per sample while its lane plays, with the cursor that Volume uses.

**Why**: `renderTrackMixerLanes` evaluates Volume and Pan per sample. Sends are read once per block (`w.sends[b]`), so a
steep ramp would step audibly and miss FR-006 and the 0.1 dB of SC-002. When the lane does not play, the block value is
used as today.

**Not chosen**: one value per block, which steps; a straight ramp between block ends, which is wrong for curves and for
points inside a block.

## R2. Sends at 0 in routed projects

**Decision**: a send is connected if its level is not 0 **or** it has a lane with points. Overriding the lane does not
change that.

**Why**: with Modular routing, or a send on a group or return, `prepareMainAudio` builds a connection only for a non-zero
level. A lane that starts at 0 would have none and would stay silent. During playback the level is whatever the lane last
wrote, so any edit made while it is at 0 would drop the connection too. Counting an overridden lane avoids a routing change
on every grab.

**Consequence**: a lane can now close a loop, for example a group sending to a return that outputs into that group. Adding
such a lane, or its first points, is refused, as a send there is refused today. An empty lane is not a connection, because
it must not affect the sound.

**Not chosen**: connecting every possible send, which adds work and latency handling to projects with no send automation.

## R3. What identifies a send in the undo history

**Decision**: callers keep naming a bus. The engine turns it into the return's track id when the gesture begins, and stores
that.

**Why**: FR-004. Positions shift when a return is deleted; ids do not. Converting inside the engine leaves the C ABI and
`MixGestureTarget.Send(trackId, bus)` as they are, and covers a return deleted during a drag.

**Restoring** goes through `setTrackSend`, which also rebuilds the routing when a send goes to or from 0. A missing track or
return is skipped.

**Not chosen**: passing a return id through the C ABI, which changes the meaning of a field for existing callers; reusing
`RoutingSendChange`, which is tied to graph snapshots and belongs to Modular connection edits.

## R4. Recording and override

**Decision**: the write keeps the return id, and matches, samples and finds its lane by it.

**Why**: `ActiveWrite` keeps the bus and samples `send(bus)`. After an earlier return is deleted, that reads another
return's level. specs/142 already keeps the lane itself right through its lane id.

**One undo step**: the surface opens the mix gesture before the write. The engine already folds the write's checkpoint into
an open gesture, which is how Volume gets one step for lane and level. Nothing new is needed.

## R5. Keep `keepLiveMix`?

**Decision**: yes, with a new comment.

**Why**: it protects send levels when another edit is undone. Once sends are undoable most cases resolve anyway, but playback
and script listeners still move a send without a step. For a recorded gesture the order is right: the graph is restored,
live levels are kept, then the gesture's own level is applied.

## R6. Dots and the right-click menu without MIDI Learn

**Decision**: a send target on the control (track id and return id), beside the master target that the BPM field uses.

**Why**: markers and the menu find a control by its MIDI Learn binding or its master target. Binding sends would make them
learnable, which is #801. The return id is resolved to a bus at each look-up, so a control cannot point at the wrong lane.
`AutomationAddress.FromMidiTarget` also gets a send case, for controller mappings that already exist.

**Not chosen**: a MIDI Learn binding with learning switched off, which every user of bindings would have to check.

## R7. Scripts

**Decision**: move `set_send` from the journal's `Covered` list to `Restorable`.

**Why**: `Covered` holds what undo does not handle and a reverted run must write back. `Restorable` also holds Volume and Pan,
for listeners, whose edits make no undo step. Sends now belong with them. Left in `Covered`, a reverted run would restore
them twice (FR-004a).

## R8. MCP addressing

**Decision**: an optional `returnTrackId` on `add_automation_lane`, `get_automation_points`, `set_automation_points` and
`remove_automation_lane`.

**Why**: `list_automation` already returns `returnTrackId`, so clients can pass back what they read. Reusing `deviceIndex`
would give one field two meanings and invite passing a position.

**Budget**: the test allows 264 KiB. The comment beside it records 261,661 bytes at an earlier commit, which leaves about
8 KB; today's size is unknown and must be measured first.

## R9. Sends on returns

The spec says returns have no sends, and the target menu offers none on a return. Modular can patch a return to another
return, and the engine accepts a lane there.

**Decision**: leave the engine as it is. Such a send undoes, records and plays like any other. Once its lane has points it
appears in the menu's list of existing automation. The menu offers no new send target on a return.

## R10. Send lanes in older projects

- **Decision**: format v43. The migration marks every saved send lane with points `overridden`; loading overrides it, and
  saving writes the state for send lanes only.
- **Rationale**: those lanes never moved a level. Playing them would change the mix of a finished project without a word.
  The maintainer chose this earlier, and the published manual describes it (nota-docs#170).
- **Alternatives**: drop the lanes (loses work); a separate dormant state (a second way of being off, with its own UI).
