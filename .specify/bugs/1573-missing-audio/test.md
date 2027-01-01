# Bug Verification: Saving with missing audio removes the clips, then the files

- **Slug**: 1573-missing-audio
- **Tested**: 2027-01-01
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md

## Checks Performed

| Check | Command / Action | Result | Notes |
|-------|------------------|--------|-------|
| Round trips with the files away, back and damaged | smoke `--missing-files` | pass | clips, take, Session clip, Sampler, Grain, Rhythm; the saved tracks are identical to a save with every file there |
| The same on the code before the fix | smoke `--missing-files` in a copy of the tree | fails, as it should | the saved project has no clips, a stray file is in `samples/` |
| Names that point outside `samples/` | smoke `--missing-files` | pass | skipped with a warning, as before |
| Content-named bundles | smoke `--bundle` | pass | |

## Not exercised

- A real iCloud or Dropbox folder, and the running app. macOS and Linux.
