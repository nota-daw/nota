# Bug Verification: A missing plug-in instrument is replaced by Volt

- **Slug**: 1572-missing-instrument
- **Tested**: 2027-01-01
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md

## Checks Performed

| Check | Command / Action | Result | Notes |
|-------|------------------|--------|-------|
| Place, state and copy of the stand-in; Try again after a rescan | native `catch2_test_pluginhost`, `catch2_test_pluginhost_clap` | pass | the rescan uses a mock CLAP back end |
| Open and save twice without the plug-in | smoke `--missing-files` | pass | same id and state file, silent track |
| A rack with a missing instrument and effect | smoke `--missing-files` | pass | |

## Not exercised

- A real plug-in removed and installed again, and the card in the running app.
- The new checks on the code before the fix.
