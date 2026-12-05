# Offline streamed reads wait for a cache slot

- Slug `streaming-offline-read-silence`
- Fixed December 4, 2026
- [Assessment](./assessment.md)
- Status applied

## Changes

| File | Change |
|---|---|
| `StreamingAudioSource.cpp` | `fillPageLocked` retries `claimVictimSlot` with a yield on the synchronous path until a slot is free. The asynchronous worker still returns and is asked again. |
| `test_media.cpp` | `testOfflineReadsWhileSlotsArePinned`: 15 readers keep the slots of one set pinned while 20,000 offline reads cycle through five pages of that set; each read must equal the decoded PCM. |

## Local verification

The original code failed the new test in every run. The fixed code passed it in every run.
