**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Develop | PR |
|---|---:|---:|
| Idle | 0 | 0 |
| 8 synth tracks | 1.7 | 1.7 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Develop | PR |
|---|---:|---:|
| 8 synth tracks | 5.2 | 5.3 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Develop | PR |
|---|---:|---:|
| 8 synth tracks | 70.3 | 65.6 |

**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Develop | PR |
|---|---:|---:|
| 16 synth tracks · 8192-frame chunks | 6.4 | 6.3 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Develop | PR |
|---|---:|---:|
| 16 synth tracks · 8192-frame chunks | 68.8 | 90.6 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-13T17:23:37Z
os: MINGW64_NT-10.0-26300 3.6.10-5a1665c8.x86_64 x86_64
cpu: AMD Ryzen 9 7900X 12-Core Processor            , 24 threads
runs: 3
build: before=../nota-base1240/src/native/nota.engine/build
build: after=src/native/nota.engine/build
```
</details>
