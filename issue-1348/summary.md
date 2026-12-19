**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Develop | Fossil PR |
|---|---:|---:|
| 8 synth tracks | 3.1 | 3.2 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Develop | Fossil PR |
|---|---:|---:|
| 8 audio tracks | 8.4 | 7.5 |
| 8 synth tracks | 3.3 | 3.3 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Develop | Fossil PR |
|---|---:|---:|
| 8 audio tracks | 56.7 | 55.4 |
| 8 synth tracks | 24.0 | 23.2 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Develop | Fossil PR |
|---|---:|---:|
| 16 synth tracks · 8192-frame chunks | 6.2 | 5.7 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Develop | Fossil PR |
|---|---:|---:|
| 16 synth tracks · 8192-frame chunks | 24.3 | 23.7 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-19T12:03:23Z
os: Darwin 25.6.0 arm64
cpu: Apple M4 Max, 14 threads
macos: 26.6.2
runs: 3 playback, 8 offline and export
build: before=/tmp/fossil-bench/before
build: after=/tmp/fossil-bench/after
```
</details>
