# Data model

- **Clip content** has a project-scoped persistent identity when shared. It owns MIDI notes, note expressions and events or an audio source with source-level edit metadata. It declares its addressable content range.
- **Clip instance** owns track, position, duration, fades and other playback parameters. Its link refers to exactly one source of the matching media type. Older projects without source linkage represent unique content.
- **Loop region** is a positive source-local interval. Playback maps instance-local time and offset through this interval. The arrangement's length can include any positive partial repeat. Audio offsets use the appropriate source time mapping and MIDI uses musical source time.
- **Occurrence** is derived from loop bounds, phase and arrangement duration. Making one occurrence unique partitions the arrangement extent and clones the needed source range, preserving audible phase and adjacent instance identity.
- **Block placement** contains stable sources and resolved target tracks and times. Validate destinations before mutating and publish the block as one undoable edit. Snapshot and save/reopen preserve group membership without copying media.

## Snapshot storage

MIDI clips use the engine's copy-on-write slice for note payloads. Shallow copies of a clip, including Arrangement copies, share the vector while it is immutable. Authoring a note change explicitly detaches or replaces the slice. Scheduling only reads the slice. This storage sharing also applies to independent duplicates. A persistent source identity will determine which instances follow a linked source edit.

## Source ID persistence

Arrangement clip instances carry an optional unsigned 64-bit source ID. The project writes it only for instances with a source ID. Restoring an older clip with no ID leaves it independent. Project restore assigns IDs after clip content and instance settings have been loaded. Independent duplication and paste start with no source ID, and copying into Session clears the Arrangement identity.
