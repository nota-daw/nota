**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 8 Dynamic EQ-8 tracks | 18.9 | 18.9 |
| 8 EQ-8 tracks | 10.0 | 10.1 |
| 32 sidechained tracks | 178 | 180 |
| 32 synth tracks | 38.0 | 39.1 |
| 8 LFO-modulated audio tracks | 69.0 | 71.1 |
| 8 Consort tracks · 64-sample buffer | 30.6 | 31.1 |
| 8 Pentad tracks · 64-sample buffer | 16.1 | 15.8 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 8 Dynamic EQ-8 tracks | 87.5 | 90.6 |
| 8 EQ-8 tracks | 32.8 | 39.1 |
| 32 sidechained tracks | 742 | 769 |
| 32 synth tracks | 133 | 138 |
| 8 LFO-modulated audio tracks | 264 | 281 |
| 8 Consort tracks · 64-sample buffer | 106 | 102 |
| 8 Pentad tracks · 64-sample buffer | 50.0 | 51.6 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 75.7 | 76.1 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 16 audio tracks · 8192-frame chunks | 331 | 312 |

<details><summary>Machine and builds</summary>

```
date: 2027-01-01T16:04:03Z
os: MINGW64_NT-10.0-19045 3.6.10-5a1665c8.x86_64 x86_64
cpu: AMD Ryzen 7 5700G with Radeon Graphics         , 6 threads
runs: 7
build: before=libs/before
build: after=libs/after
```
</details>
