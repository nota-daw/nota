# Rhythm sample names turn into hashes verification

- `tests/Nota.SmokeTest --bundle` passed: a Rhythm kit with "Kick 01" / "Snare 02"
  one-shots round-trips through `project.json` with the names intact, and a
  document with the names stripped falls back to its source's name (0 warnings).
- The full smoke suite and `Nota.App` build passed.
- After the fixture change, Release `--bundle` passed on macOS using local native
  libraries. A standalone .NET check round-tripped a Windows path and confirmed
  that the track name survived removal of the voice names.

- The expanded macOS Release `--bundle` test failed three checks before the
  source fix and passed afterward. It verifies both names and source paths on
  disk before and after a reload and re-save, plus legacy name recovery.
