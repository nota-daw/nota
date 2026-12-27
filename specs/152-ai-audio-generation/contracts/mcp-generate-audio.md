# Contract: MCP `generate_audio`

Safety: Change. Parameters: `kind` (loop | melody | vocal), `description`, `bars`, `startBeat`, `trackId` (-1: new track), `key` ("A minor", "project", "none"; default project, none for loop), `lyrics`, `language`, `voiceOnly` (true).

Returns the track, clip index, file, model, heard tempo, whether the notes fit, and the shift.

Makes one variation and places it as one undo step with the same fit as the panel. It never downloads, never accepts terms and never changes the picked model: without a usable model it answers how the user can install one.
