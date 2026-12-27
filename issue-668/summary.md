**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before | This PR |
|---|---:|---:|
| Idle | 0 | 0 |
| 1 audio track | 0.2 | 0 |
| 8 audio tracks | 10.8 | 11.7 |
| 32 audio tracks | 65.3 | 63.9 |
| 8 synth tracks | 0 | 0 |
| 32 synth tracks | 8.4 | 8.6 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 1 audio track | 20.9 | 22.1 |
| 8 audio tracks | 44.4 | 44.3 |
| 32 audio tracks | 136 | 134 |
| 8 synth tracks | 14.3 | 13.8 |
| 32 synth tracks | 36.4 | 35.2 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 1 audio track | 21.9 | 21.9 |
| 8 audio tracks | 164 | 195 |
| 32 audio tracks | 706 | 719 |
| 8 synth tracks | 46.9 | 59.4 |
| 32 synth tracks | 156 | 133 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 62.8 | 69.0 |
| 16 synth tracks · 8192-frame chunks | 15.2 | 14.9 |
| 64 audio tracks · 8192-frame chunks | 241 | 241 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 320 | 325 |
| 16 synth tracks · 8192-frame chunks | 37.5 | 59.4 |
| 64 audio tracks · 8192-frame chunks | 1,312 | 1,325 |

**Late blocks at small buffers (heavy sessions)** — % of blocks late, median. Lower is better.

| | Before | This PR |
|---|---:|---:|
| 128 audio tracks · 64-sample buffer | 1.8 | 1.8 |

**CPU at small buffers (heavy sessions)** — % of one core, median. Lower is better.

| | Before | This PR |
|---|---:|---:|
| 128 audio tracks · 64-sample buffer | 283 | 266 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-27T22:30:24Z
os: MINGW64_NT-10.0-19045 3.6.10-5a1665c8.x86_64 x86_64
cpu: AMD Ryzen 7 5700G with Radeon Graphics         , 6 threads
runs: 3
build: before=<6ac59ec0>/src/native/nota.engine/build
build: after=src/native/nota.engine/build
```
</details>
