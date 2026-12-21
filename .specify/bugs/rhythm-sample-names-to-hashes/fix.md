# Rhythm sample names turn into hashes fix

`VoiceSampleDto` now carries `Name` (the file name the one-shot was imported
under, no extension) and `Source` (the original file, written when known).
`ProjectService.Capture` writes the name beside the bundle path; `ApplyDocument`
restores it after `RememberSample` and writes the derived name back into the
document so a re-save keeps it. A pre-fix document with a `Source` gets its
name back once and remembers the source for the next save.

The legacy fixture now uses JsonNode to remove only voice names and serialize
the kick source path with JSON escaping. Production code is unchanged.

Capture now writes the optional Source via SourceOf. Restore remembers the
source even when the saved display name is present. Only a missing name is
derived from the file path. The legacy fixture removes names from a real save.
