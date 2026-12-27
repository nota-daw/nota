**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 32 audio tracks | 162 | 163 |
| 32 synth tracks | 41.4 | 42.1 |
| 32 sidechained tracks | 209 | 212 |
| 8 effect rack tracks | 14.9 | 15.3 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 32 audio tracks | 747 | 750 |
| 32 synth tracks | 139 | 142 |
| 32 sidechained tracks | 816 | 811 |
| 8 effect rack tracks | 51.6 | 51.6 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Before | This PR |
|---|---:|---:|
| 64 audio tracks · 8192-frame chunks | 285 | 283 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Before | This PR |
|---|---:|---:|
| 64 audio tracks · 8192-frame chunks | 1,345 | 1,325 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-26T16:07:27Z
os: Windows 10 Pro 19045
cpu: AMD Ryzen 7 5700G with Radeon Graphics, 4 threads
runs: 5, interleaved
build: before=6e8b1ce6 (develop)
build: after=1b7f4ab3 (this PR)
```
</details>
