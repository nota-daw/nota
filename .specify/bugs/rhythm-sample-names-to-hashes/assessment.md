# Rhythm sample names turn into hashes assessment

- Scope [#608](https://github.com/nota-daw/nota/issues/608)
- Verdict valid
- Source report by ambertape; kit list / sample chip shows real names until save + reopen

A Nota Rhythm voice stores its one-shot in the content-addressed bundle
(`samples/<hash>.wav`), and `project.json` kept only that path
(`VoiceSampleDto`: voice, sample, synth). On reload, `ProjectService` re-registers
the bundle file and `SampleProvenance` seeds the sample's name from the file's
leaf — the content hash. The Kit list and the voice's sample chip therefore
display the hash instead of "Kick 01" after reopening.

Fix: persist the user-visible name beside the path on save, restore it on load,
and fall back to the original file's name for documents saved before the fix.

Windows CI on PR #1367 failed before loading the legacy fixture. Inserting a raw Windows path into JSON produced invalid escapes. The normal round trip passed.

Greptile identified a second gap in #1367. Capture omitted the original source,
and ApplyDocument restored it only for unnamed voices. The legacy fixture
inserted the missing field itself, masking the loss across saves.
