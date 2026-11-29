**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| Idle | 0 | 0 |
| 1 audio track | 3.3 | 3.5 |
| 8 audio tracks | 18.3 | 19.0 |
| 32 audio tracks | 30.1 | 30.2 |
| 8 synth tracks | 4.1 | 4.2 |
| 32 synth tracks | 13.0 | 13.5 |
| 8 sidechained tracks | 20.0 | 19.3 |
| 32 sidechained tracks | 30.8 | 30.9 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| 1 audio track | 5.7 | 4.3 |
| 8 audio tracks | 5.9 | 5.9 |
| 32 audio tracks | 21.1 | 20.9 |
| 8 synth tracks | 2.1 | 2.2 |
| 32 synth tracks | 7.0 | 7.4 |
| 8 sidechained tracks | 12.1 | 11.9 |
| 32 sidechained tracks | 28.8 | 28.4 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| 1 audio track | 5.7 | 4.3 |
| 8 audio tracks | 48.9 | 46.9 |
| 32 audio tracks | 193 | 192 |
| 8 synth tracks | 20.3 | 20.4 |
| 32 synth tracks | 68.0 | 70.6 |
| 8 sidechained tracks | 72.5 | 71.6 |
| 32 sidechained tracks | 217 | 215 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 12.5 | 13.1 |
| 16 synth tracks · 8192-frame chunks | 5.3 | 8.2 |
| 64 audio tracks · 8192-frame chunks | 36.4 | 36.0 |
| 16 sidechained tracks · 8192-frame chunks | 17.6 | 17.8 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 89.9 | 92.9 |
| 16 synth tracks · 8192-frame chunks | 26.2 | 34.1 |
| 64 audio tracks · 8192-frame chunks | 306 | 302 |
| 16 sidechained tracks · 8192-frame chunks | 91.3 | 92.0 |

**Late blocks at small buffers (heavy sessions)** — % of blocks late, median. Lower is better.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 3.9 | 4.1 |
| 128 audio tracks · 64-sample buffer | 0.04 | 0.04 |
| 192 audio tracks · 64-sample buffer | 6.3 | 7.6 |

**CPU at small buffers (heavy sessions)** — % of one core, median. Lower is better.

| | PR #1109 fd0a9c53 | Global 14886401 |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 116 | 129 |
| 128 audio tracks · 64-sample buffer | 77.9 | 78.1 |
| 192 audio tracks · 64-sample buffer | 183 | 175 |

<details><summary>Machine and builds</summary>

```
date: 2026-11-29T09:40:22Z
os: Darwin 25.6.0 arm64
cpu: Apple M4 Max, 14 threads
macos: 26.6.2
runs: 3
build: parent=/tmp/nota-1110-evidence/parent-fd0a-lib
build: current=/tmp/nota-1110-evidence/current-14886401-lib
```
</details>
