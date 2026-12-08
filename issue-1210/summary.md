**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before (develop) | This PR |
|---|---:|---:|
| Idle | 0 | 0 |
| 8 Flux tracks | 9.5 | 9.4 |
| 8 LFO-modulated audio tracks | 12.1 | 12.2 |
| 1 audio track | 1.8 | 1.8 |
| 8 audio tracks | 11.9 | 11.9 |
| 32 audio tracks | 33.1 | 33.2 |
| 8 synth tracks | 2.6 | 2.6 |
| 32 synth tracks | 9.2 | 9.2 |
| 8 sidechained tracks | 13.4 | 13.4 |
| 32 sidechained tracks | 35.5 | 35.4 |
| 8 effect rack tracks | 3.4 | 3.4 |
| 8 true-peak limiter tracks | 4.9 | 4.9 |
| 8 EQ-8 tracks | 1.4 | 1.4 |
| 8 Dynamic EQ-8 tracks | 6.0 | 5.9 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before (develop) | This PR |
|---|---:|---:|
| 1 audio track | 7.8 | 7.0 |
| 8 audio tracks | 16.7 | 16.8 |
| 32 audio tracks | 64.5 | 64.6 |
| 8 synth tracks | 3.8 | 3.9 |
| 32 synth tracks | 15.0 | 15.1 |
| 8 Flux tracks | 13.4 | 13.4 |
| 8 LFO-modulated audio tracks | 19.3 | 18.9 |
| 8 sidechained tracks | 27.1 | 27.1 |
| 32 sidechained tracks | 79.2 | 79.1 |
| 8 effect rack tracks | 4.7 | 4.6 |
| 8 true-peak limiter tracks | 7.0 | 6.9 |
| 8 EQ-8 tracks | 2.0 | 1.9 |
| 8 Dynamic EQ-8 tracks | 7.9 | 7.8 |
| 8 Consort tracks · 64-sample buffer | 7.1 | 7.2 |
| 8 Pentad tracks · 64-sample buffer | 3.2 | 3.2 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop) | This PR |
|---|---:|---:|
| 1 audio track | 7.8 | 7.0 |
| 8 audio tracks | 64.9 | 65.5 |
| 32 audio tracks | 254 | 254 |
| 8 synth tracks | 14.3 | 15.3 |
| 32 synth tracks | 58.2 | 58.5 |
| 8 Flux tracks | 52.1 | 51.4 |
| 8 LFO-modulated audio tracks | 72.7 | 72.1 |
| 8 sidechained tracks | 85.3 | 85.2 |
| 32 sidechained tracks | 288 | 288 |
| 8 effect rack tracks | 18.1 | 16.8 |
| 8 true-peak limiter tracks | 26.7 | 26.3 |
| 8 EQ-8 tracks | 7.4 | 6.7 |
| 8 Dynamic EQ-8 tracks | 30.7 | 30.2 |
| 8 Consort tracks · 64-sample buffer | 26.7 | 27.2 |
| 8 Pentad tracks · 64-sample buffer | 11.1 | 11.0 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before (develop) | This PR |
|---|---:|---:|
| 8 Flux tracks · 8192-frame chunks | 16.4 | 15.0 |
| 16 LFO-modulated audio tracks · 8192-frame chunks | 36.0 | 35.8 |
| 16 audio tracks · 8192-frame chunks | 32.8 | 32.9 |
| 16 synth tracks · 8192-frame chunks | 8.0 | 9.1 |
| 64 audio tracks · 8192-frame chunks | 129 | 129 |
| 16 sidechained tracks · 8192-frame chunks | 42.3 | 42.1 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop) | This PR |
|---|---:|---:|
| 8 Flux tracks · 8192-frame chunks | 58.4 | 53.8 |
| 16 LFO-modulated audio tracks · 8192-frame chunks | 140 | 140 |
| 16 audio tracks · 8192-frame chunks | 123 | 123 |
| 16 synth tracks · 8192-frame chunks | 25.7 | 29.2 |
| 64 audio tracks · 8192-frame chunks | 490 | 490 |
| 16 sidechained tracks · 8192-frame chunks | 136 | 135 |

**Late blocks at small buffers (heavy sessions)** — % of blocks late, median. Lower is better.

| | Before (develop) | This PR |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 0 | 0 |
| 128 audio tracks · 64-sample buffer | 4.1 | 1.6 |
| 192 audio tracks · 64-sample buffer | 0.05 | 0.05 |

**CPU at small buffers (heavy sessions)** — % of one core, median. Lower is better.

| | Before (develop) | This PR |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 62.6 | 62.4 |
| 128 audio tracks · 64-sample buffer | 103 | 114 |
| 192 audio tracks · 64-sample buffer | 180 | 179 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-07T23:49:49Z
os: Darwin 27.2.0 arm64
cpu: Apple M2, 8 threads
macos: 27.2.1
runs: 3
build: before=/tmp/pr-1210-bench/libs/before
build: after=/tmp/pr-1210-bench/libs/after
```
</details>
