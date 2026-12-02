**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before (develop) | After (#1151) |
|---|---:|---:|
| Idle | 0 | 0 |
| 8 audio tracks | 18.3 | 18.1 |
| 8 EQ-8 tracks | 3.1 | 3.0 |
| 8 Dynamic EQ-8 tracks | 9.5 | 9.8 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before (develop) | After (#1151) |
|---|---:|---:|
| 8 audio tracks | 16.4 | 16.0 |
| 8 EQ-8 tracks | 2.3 | 2.5 |
| 8 Dynamic EQ-8 tracks | 8.7 | 9.0 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop) | After (#1151) |
|---|---:|---:|
| 8 audio tracks | 64.1 | 63.0 |
| 8 EQ-8 tracks | 9.1 | 10.0 |
| 8 Dynamic EQ-8 tracks | 34.2 | 35.2 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-02T18:05:28Z
os: Darwin 27.2.0 arm64
cpu: Apple M2, 8 threads
macos: 27.2.1
runs: 3
build: before=/tmp/nota-bench-1151/libs/before
build: after=/tmp/nota-bench-1151/libs/after
```
</details>
