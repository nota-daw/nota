# Bug Assessment: Saving with missing audio removes the clips, then the files

- **Slug**: 1573-missing-audio
- **Created**: 2027-01-01
- **Source**: https://github.com/nota-daw/nota/issues/1573 (host `github.com`, allowlisted)
- **Verdict**: valid
- **Severity**: critical — can delete the only copy of a recording

## Symptom

A clip whose file is not in `samples/` yet (iCloud, Dropbox) is skipped on open. Saving writes a project
without it. Once the file arrives, the next save prunes it as unreferenced. Expected: the clip and the file
both survive.

## Reproduction

1. Save a project with two audio clips. 2. Move `samples/` away, open, save. 3. Put the files back, open, save.

## Suspected Code Paths

- `ProjectService.ApplyDocument` — skips clips, takes and Session takes it can't load; replaces a Sampler
  by Volt; leaves a Grain or Rhythm voice empty. All of them lose the reference on save.
- `BundleContent.PruneUnreferenced` — deletes what the manifest no longer names. Correct by itself.

## Root Cause Hypothesis

Capture reads the engine, and the engine never learns about content that could not be loaded. Confidence: high.

## Proposed Remediation

**Preferred**: load a silent stand-in for each missing file and remember, by sample id, the name it stands
for. Capture writes that name back. Save never writes the stand-in's silence under that name, and the name
stays referenced, so the file is not pruned. Saving to another folder copies the file if it has arrived.
This covers clips, takes, Session takes, Sampler, Grain and Rhythm by one path.

**Alternative**: keep skipped clips in a side list and merge them on save. Rejected: moving, deleting or
undoing around them can't work, and the user doesn't see them.

**Tests**: bundle round trip per content kind with the files away, back, and saved twice; Save As.

## Risks & Considerations

- **Worst case**: silence saved under the real file's name would destroy the recording. Save must refuse it
  even when the file is absent; the tests check that the file is not created.
- The manifest doesn't store the file's length or rate. A clip that plays "to the end" must be saved
  that way again, not with the stand-in's length.
- A stand-in must be long enough for every clip that uses it, or offsets and warp markers could be clamped.
- Exports are silent where a file is missing. The warning on open says which files.
- Deleting the clip on purpose still releases the file, as today.
- Missing `plugin-states/` files (#1574) are the same class of bug and are not part of this fix.
