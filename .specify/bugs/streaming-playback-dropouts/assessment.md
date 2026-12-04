# Disk streaming playback dropouts

- Slug `streaming-playback-dropouts`
- Created December 4, 2026
- [Release PR #1181](https://github.com/nota-daw/nota/pull/1181)
- Source host `github.com` (allowlisted)
- [Approved streaming work in #1050](https://github.com/nota-daw/nota/issues/1050)
- Verdict valid, severity high

## Symptoms and reproduction

- A decoder worker can replace a cache slot while live rendering reads its PCM. Render repeatedly from a shared source while seeking to conflicting cache pages.
- Duplicated or trimmed clips playing distant positions of one file can starve one clip. Request both playback ranges repeatedly and check both against decoded PCM.
- Session audio can go silent past the preloaded pages. Launch a streamed file from stopped transport, using both a slot and a scene, and follow playback beyond the initial prefetch.

## Root cause

The sequence counter in `StreamingAudioSource` detects some overlapping reads and writes after the samples have already raced. Asynchronous requests also share one cursor, so later callers replace earlier requests. Session starts go through `EngineRuntime::playClock`, which skips the streaming state transition, leaving the worker asleep after priming.

## Remediation

Protect slot data with lock-free reader pins and give the decoder exclusive ownership when publishing a page. Queue bounded, deduplicated page requests from all read positions and keep recently used pages resident. Activate and wake streaming for Session starts before enqueuing transport play. Keep synchronous reads for offline rendering. Verify concurrent read integrity, multiple playback positions, and Session slot and scene rendering.

## Risks

The callback must perform bounded work without locks, allocation, or I/O. Cache capacity and disk throughput still bound how many disjoint windows can be served.
