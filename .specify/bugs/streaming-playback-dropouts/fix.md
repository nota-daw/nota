# Disk streaming playback fixes

- Slug `streaming-playback-dropouts`
- Fixed December 4, 2026
- [Assessment](./assessment.md)
- Status applied

## Changes

| File | Change |
|---|---|
| `StreamingAudioSource.h` and `StreamingAudioSource.cpp` | Reader pins protect each slot's PCM. A decoder publishes its scratch buffer only after claiming an unpinned slot. A bounded mailbox preserves page requests from concurrent renderers, and replacement favors pages with recent playback. |
| `EngineTransport.cpp` | Session clock start enables streaming and wakes the disk scheduler before transport play is queued. |
| `test_media.cpp` | Verifies two remote windows in opposite directions and compares PCM under concurrent cache replacement. |
| `DiskStreamingAndHybridBufferTests.cs` | Launches a clip and a scene from stopped transport and checks that async reads continue past priming without underruns. |

## Local verification

The baseline failed the two-window test and became silent in both Session launch tests. The fixed media test passed with ThreadSanitizer.
