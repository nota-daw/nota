# Research: ARA2 plug-ins on audio clips

What the editor does inside the window was measured in [`windows-trial.md`](windows-trial.md). Everything here comes from the ARA SDK 2.3.0 headers, JUCE 8.0.14 and Nota's code.

## R1. JUCE's ARA hosting classes

**Decision**: use `juce_ARAHosting.h` with `JUCE_PLUGINHOST_ARA=1`, and the ARA SDK as two pinned downloads.

**Rationale**: they own the factory, the binding and object lifetimes, and JUCE is already Nota's VST3 host.

**Alternatives**: calling the ARA C interface directly repeats that work. The `ARA_SDK` umbrella repository brings examples and a VST3 SDK that are not needed.

## R2. One document per plug-in, and it outlives edits

**Decision**: the document belongs to the plug-in device. Nota's undo keeps old graphs that share device objects, so undoing a removal brings back the same document with its edits. Edited versions are kept while the device lives, even when no clip uses them.

**Alternatives**: one document per project would let plug-ins share analysis, but every track would then depend on the others for saving and removal.

## R3. Edited versions follow the clip through a shared link

**Decision**: `AudioClip` gets a `shared_ptr` to a link with a stable id. Copying a clip copies the pointer.

- Split: both halves keep the link and play different parts of the source, so they share the edits.
- Copy: two clips with one link whose source ranges overlap. When the edit is published, the later one gets a new link that starts as a copy of the first.
- Take change or relinked file: another source, so another edited version under the same id.
- Undo and redo restore the pointer with the graph.

**Alternatives**: changing every operation that moves or copies clips; there are dozens, and a missed one would lose edits.

## R4. Sound

**Facts**: a playback renderer ignores its input and outputs all its regions mixed. Arrangement clips on a track do not overlap.

**Decision**: the engine renders two things for the track: the clips that are not ready, as recorded, and a gain curve for the ready ones, made by the existing clip mixer with a constant source. The plug-in's output is multiplied by the curve and added to the rest. `PluginEffect` already delays its dry signal by the host block (64 frames), and both go through that delay line.

The plug-in runs first, wherever its card stands in the chain.

**Exception**: some plug-ins, OpenVoxTuner among them, take the ARA musical context but still process the live input. Nota finds out once, when the plug-in is bound: with no regions and noise at the input, a renderer is silent. A plug-in that is not gets the ordinary track signal and is treated as an effect with ARA information.

**Alternatives**: one plug-in instance per clip would separate them, at a high cost in memory and load time.

## R5. Changing regions while playing

**Fact**: regions may be added to or removed from a renderer only while the plug-in is unprepared. Their properties may change at any time.

**Decision**: moves and trims only update properties. For additions and removals the message thread closes a gate, waits for the block in progress, releases the plug-in, changes the regions, prepares it and opens the gate. The audio thread never waits: while the gate is closed the track plays its clips as recorded.

## R6. Region positions

- Times are seconds on the same clock the plug-in gets in its play head.
- The host block is flushed when the position jumps or playback starts, so the first samples after a start or loop are right.
- A looped clip becomes one region per repetition, placed by the song's beats and stretched for the tempo where it plays, as Nota's own loops are. With more than 16,384 repetitions it gets none and plays as recorded.
- Warp: one region per span between warp markers and tempo changes, with time stretching. Spans inside a tempo ramp are cut at each beat.
- Reversed clips read the source backwards. Transposed clips present it at a scaled sample rate. Both are separate sources with their own edits.
- A plug-in without time stretching gets the clip at its recorded speed, from the clip's start and no longer than the clip.

## R7. Analysis

**Decision**: a source is ready when the plug-in has no analysis running for it, after Nota requested analysis of the content types the factory lists. With no such types it is ready at once. Progress comes from the plug-in's own notifications, collected on the message thread.

Export, freeze, bounce and stems wait before they stop the audio device. A plug-in that is still loading starts on its clips only once it has loaded, so they look again after the loads. The wait can be cancelled. A failed analysis counts as finished: the clip plays as recorded and says so.

## R8. Saving

**Decision**: the plug-in's saved state becomes a small container with the plug-in's own state and the ARA archive with its list of ids. State without the container's mark is read as before. Edits restore when a clip with a known id appears. Ids that nothing has claimed keep their original archive, which is saved again unchanged. So do edits the plug-in fails to restore. The version it has instead is saved beside them only once it differs from what it was after the failure, which means that it was edited.

A plug-in that is unloaded with its track and loaded again has a new document. The clips and their edits are given to it again.

A plug-in that is not installed used to be dropped when the project opened, and its state with it. It now stays in the chain as a device that could not load, for every effect plug-in, and its state is saved again unchanged. The clip's link id is a new optional field in the project.

Older Nota versions would hand the container to the plug-in as its state, so the project format version goes up.

## R9. Interface

**Decision**: a holder component is parented into the window that `NativeControlHost` makes. The editor is asked for the slot's size, and the size it takes decides between card and panel. A larger editor sits in a JUCE viewport.

- Clipping: a window region on Avalonia's outer window. macOS has no such region, so the editor is shown there only as a whole.
- Overlap: the holder is hidden while a dialog or menu drawn in the main window covers it.
- Keys: the same path as today's plug-in windows.
- Closing: the editor closes before its window, the project or the engine.

## R10. Which plug-ins support ARA

**Decision**: the scanner builds with ARA too, so `PluginDescription::hasARAExtension` is filled and saved in the catalog. A catalog from before has no such mark; an ARA plug-in is then recognised when it loads, and listed after the next scan.
