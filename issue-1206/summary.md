**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| Idle | 0 | 0 |
| 1 audio track | 6.1 | 6.2 |
| 8 audio tracks | 33.3 | 32.4 |
| 32 audio tracks | 39.4 | 39.8 |
| 8 synth tracks | 6.7 | 6.8 |
| 32 synth tracks | 21.1 | 21.3 |
| 8 sidechained tracks | 34.2 | 33.6 |
| 32 sidechained tracks | 41.5 | 41.3 |
| 8 effect rack tracks | 8.7 | 8.9 |
| 8 true-peak limiter tracks | 10.0 | 10.9 |
| 8 EQ-8 tracks | 3.9 | 3.8 |
| 8 Dynamic EQ-8 tracks | 13.9 | 13.8 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| 1 audio track | 7.8 | 7.0 |
| 8 audio tracks | 17.0 | 16.5 |
| 32 audio tracks | 65.6 | 63.5 |
| 8 synth tracks | 3.8 | 3.6 |
| 32 synth tracks | 14.7 | 14.7 |
| 8 sidechained tracks | 26.3 | 26.3 |
| 32 sidechained tracks | 78.0 | 79.5 |
| 8 effect rack tracks | 4.4 | 4.5 |
| 8 true-peak limiter tracks | 6.7 | 6.8 |
| 8 EQ-8 tracks | 2.0 | 1.9 |
| 8 Dynamic EQ-8 tracks | 7.3 | 7.4 |
| 8 Consort tracks · 64-sample buffer | 7.0 | 6.6 |
| 8 Pentad tracks · 64-sample buffer | 3.0 | 3.0 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| 1 audio track | 7.8 | 7.0 |
| 8 audio tracks | 65.4 | 64.1 |
| 32 audio tracks | 256 | 250 |
| 8 synth tracks | 14.7 | 13.7 |
| 32 synth tracks | 57.4 | 57.6 |
| 8 sidechained tracks | 83.1 | 83.2 |
| 32 sidechained tracks | 284 | 286 |
| 8 effect rack tracks | 17.3 | 17.6 |
| 8 true-peak limiter tracks | 26.4 | 26.6 |
| 8 EQ-8 tracks | 7.7 | 7.6 |
| 8 Dynamic EQ-8 tracks | 28.7 | 28.1 |
| 8 Consort tracks · 64-sample buffer | 26.2 | 25.4 |
| 8 Pentad tracks · 64-sample buffer | 10.4 | 10.4 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 32.0 | 33.2 |
| 16 synth tracks · 8192-frame chunks | 9.5 | 11.6 |
| 64 audio tracks · 8192-frame chunks | 127 | 126 |
| 16 sidechained tracks · 8192-frame chunks | 41.9 | 41.6 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 122 | 124 |
| 16 synth tracks · 8192-frame chunks | 30.3 | 37.2 |
| 64 audio tracks · 8192-frame chunks | 484 | 483 |
| 16 sidechained tracks · 8192-frame chunks | 134 | 133 |

**Late blocks at small buffers (heavy sessions)** — % of blocks late, median. Lower is better.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 0 | 0 |
| 128 audio tracks · 64-sample buffer | 0.88 | 0.63 |
| 192 audio tracks · 64-sample buffer | 1.5 | 1.4 |

**CPU at small buffers (heavy sessions)** — % of one core, median. Lower is better.

| | Before (develop) | After (#1206) |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 70.9 | 71.4 |
| 128 audio tracks · 64-sample buffer | 198 | 155 |
| 192 audio tracks · 64-sample buffer | 264 | 259 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-05T23:47:45Z
os: Darwin 27.2.0 arm64
cpu: Apple M2, 8 threads
macos: 27.2.1
runs: 3
build: before=/tmp/nota-bench-1206/libs/before
build: after=/tmp/nota-bench-1206/libs/after
```
</details>
