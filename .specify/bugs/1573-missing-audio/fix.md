# Bug Fix: Saving with missing audio removes the clips, then the files

- **Slug**: 1573-missing-audio
- **Fixed**: 2027-01-01
- **Assessment**: ./assessment.md
- **Status**: applied

## Changes

| File | Change |
|------|--------|
| `Nota.Infrastructure/Persistence/BundleSamples.cs` (new) | loads a bundle's sample, or a silent stand-in for one that is missing or can't be read; remembers by sample id which file the stand-in is for; one warning per file |
| `Nota.Infrastructure/Persistence/ProjectService.cs` | clips, takes, Session clips, Sampler, Grain and Rhythm voices load through it; `RegisterSample` writes the missing file's name back; `Save` never writes a stand-in, and copies the file to another folder if it has arrived |
| `Nota.Infrastructure/Persistence/ProjectStore.cs` | passes `SampleStreaming`, which deletes a streamed stand-in's temp file |
| `tests/Nota.SmokeTest/MissingFilesTests.cs`, `Program.cs` | round trips (`--missing-files`), also in the full run |

## Notes

- A file that exists but can't be decoded, such as a partial download, is treated as missing and isn't overwritten.
- A stand-in's audio is hashed as silence, so the waveform cache can't store its picture under the recording's name.
- If the same audio is imported again, it is saved under the missing file's name.

## Known limits

- A clip that plays to the end of a missing file looks 10 seconds long, or longer: the manifest has no file length. It is
  still saved as "to the end".
- A warped clip saved without markers (format v5) gets markers made from the stand-in's length.
- The project has to be opened again to hear a file that arrived.
- A Sampler or Grain whose file is missing can't be grouped into a rack (`GroupRefusal.MissingSample`): a rack saves the
  audio itself, so the silence would replace the recording for good. Found in review.
