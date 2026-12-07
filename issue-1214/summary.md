**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before (develop 84baaef9) | This PR |
|---|---:|---:|
| Idle | 0 | 0 |
| 8 audio tracks | 12.0 | 11.1 |
| 8 synth tracks | 0 | 0 |
| 8 Flux tracks | 10.9 | 13.0 |
| 8 LFO-modulated audio tracks | 11.7 | 15.8 |
| 8 effect rack tracks | 0 | 0 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before (develop 84baaef9) | This PR |
|---|---:|---:|
| 8 audio tracks | 46.8 | 47.6 |
| 8 synth tracks | 12.6 | 12.6 |
| 8 Flux tracks | 40.5 | 41.6 |
| 8 LFO-modulated audio tracks | 46.2 | 63.9 |
| 8 effect rack tracks | 12.4 | 12.4 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop 84baaef9) | This PR |
|---|---:|---:|
| 8 audio tracks | 172 | 159 |
| 8 synth tracks | 40.6 | 35.9 |
| 8 Flux tracks | 158 | 164 |
| 8 LFO-modulated audio tracks | 166 | 212 |
| 8 effect rack tracks | 48.4 | 42.2 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before (develop 84baaef9) | This PR |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 83.2 | 81.9 |
| 8 Flux tracks · 8192-frame chunks | 37.7 | 37.7 |
| 16 LFO-modulated audio tracks · 8192-frame chunks | 84.7 | 110 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before (develop 84baaef9) | This PR |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 294 | 291 |
| 8 Flux tracks · 8192-frame chunks | 138 | 131 |
| 16 LFO-modulated audio tracks · 8192-frame chunks | 303 | 384 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-07T14:30:32Z
os: MINGW64_NT-10.0-19045 3.6.10-5a1665c8.x86_64 x86_64
cpu: AMD Ryzen 7 5700G with Radeon Graphics         , 4 threads
runs: 3
build: before=develop 84baaef9 (Release, MSVC 14.44)
build: after=codex/1214-render-partitions 415f085e (Release, MSVC 14.44)
```
</details>
