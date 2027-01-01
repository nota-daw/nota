**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before | This PR |
|---|---:|---:|
| Idle | 0 | 0 |
| 8 Flux tracks | 11.9 | 11.9 |
| 8 LFO-modulated audio tracks | 20.1 | 18.4 |
| 1 audio track | 0 | 0 |
| 8 audio tracks | 13.9 | 13.1 |
| 32 audio tracks | 68.5 | 66.4 |
| 8 synth tracks | 0 | 0.3 |
| 32 synth tracks | 8.3 | 9.8 |
| 8 sidechained tracks | 20.3 | 18.7 |
| 32 sidechained tracks | 74.0 | 80.5 |
| 8 effect rack tracks | 0.3 | 0.8 |
| 8 true-peak limiter tracks | 0.2 | 1.2 |
| 8 EQ-8 tracks | 0 | 0.2 |
| 8 Dynamic EQ-8 tracks | 3.1 | 6.4 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 1 audio track | 21.0 | 20.7 |
| 8 audio tracks | 49.9 | 55.4 |
| 32 audio tracks | 211 | 155 |
| 8 synth tracks | 16.9 | 16.8 |
| 32 synth tracks | 49.4 | 46.8 |
| 8 Flux tracks | 52.5 | 44.7 |
| 8 LFO-modulated audio tracks | 71.3 | 71.8 |
| 8 sidechained tracks | 70.5 | 70.8 |
| 32 sidechained tracks | 170 | 202 |
| 8 effect rack tracks | 17.5 | 15.6 |
| 8 true-peak limiter tracks | 18.1 | 17.7 |
| 8 EQ-8 tracks | 8.3 | 10.8 |
| 8 Dynamic EQ-8 tracks | 28.1 | 49.7 |
| 8 Consort tracks · 64-sample buffer | 31.1 | 32.0 |
| 8 Pentad tracks · 64-sample buffer | 16.5 | 17.4 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 1 audio track | 20.3 | 20.3 |
| 8 audio tracks | 191 | 195 |
| 32 audio tracks | 733 | 728 |
| 8 synth tracks | 53.1 | 51.6 |
| 32 synth tracks | 139 | 133 |
| 8 Flux tracks | 166 | 191 |
| 8 LFO-modulated audio tracks | 258 | 247 |
| 8 sidechained tracks | 203 | 219 |
| 32 sidechained tracks | 802 | 820 |
| 8 effect rack tracks | 51.6 | 50.0 |
| 8 true-peak limiter tracks | 78.1 | 70.3 |
| 8 EQ-8 tracks | 29.7 | 35.9 |
| 8 Dynamic EQ-8 tracks | 73.4 | 71.9 |
| 8 Consort tracks · 64-sample buffer | 87.5 | 100 |
| 8 Pentad tracks · 64-sample buffer | 53.1 | 64.1 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 8 Flux tracks · 8192-frame chunks | 40.0 | 40.6 |
| 16 LFO-modulated audio tracks · 8192-frame chunks | 116 | 122 |
| 16 audio tracks · 8192-frame chunks | 81.1 | 81.5 |
| 16 synth tracks · 8192-frame chunks | 18.9 | 18.5 |
| 64 audio tracks · 8192-frame chunks | 302 | 308 |
| 16 sidechained tracks · 8192-frame chunks | 94.9 | 94.7 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 8 Flux tracks · 8192-frame chunks | 150 | 133 |
| 16 LFO-modulated audio tracks · 8192-frame chunks | 466 | 472 |
| 16 audio tracks · 8192-frame chunks | 289 | 344 |
| 16 synth tracks · 8192-frame chunks | 54.7 | 54.7 |
| 64 audio tracks · 8192-frame chunks | 1,314 | 1,308 |
| 16 sidechained tracks · 8192-frame chunks | 366 | 392 |

**Late blocks at small buffers (heavy sessions)** — % of blocks late, median. Lower is better.

| | Before | This PR |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 0.4 | 0.64 |
| 128 audio tracks · 64-sample buffer | 7.8 | 6.7 |
| 192 audio tracks · 64-sample buffer | 79.8 | 66.5 |

**CPU at small buffers (heavy sessions)** — % of one core, median. Lower is better.

| | Before | This PR |
|---|---:|---:|
| 64 audio tracks · 128-sample buffer | 152 | 135 |
| 128 audio tracks · 64-sample buffer | 324 | 318 |
| 192 audio tracks · 64-sample buffer | 496 | 515 |

<details><summary>Machine and builds</summary>

```
date: 2027-01-01T15:12:08Z
os: MINGW64_NT-10.0-19045 3.6.10-5a1665c8.x86_64 x86_64
cpu: AMD Ryzen 7 5700G with Radeon Graphics         , 6 threads
runs: 3
build: before=libs/before
build: after=libs/after
```
</details>
