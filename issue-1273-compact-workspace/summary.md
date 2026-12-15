**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | 316e8df3 | 1f93b931 |
|---|---:|---:|
| Idle | 0 | 0 |
| 8 audio tracks | 7.8 | 7.5 |
| 8 synth tracks | 2.0 | 1.6 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | 316e8df3 | 1f93b931 |
|---|---:|---:|
| 32 audio tracks | 41.8 | 43.5 |
| 32 synth tracks | 14.0 | 13.8 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | 316e8df3 | 1f93b931 |
|---|---:|---:|
| 32 audio tracks | 561 | 659 |
| 32 synth tracks | 152 | 162 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-15T06:07:26Z
os: MINGW64_NT-10.0-26300 3.6.10-5a1665c8.x86_64 x86_64
cpu: AMD Ryzen 9 7900X 12-Core Processor            , 24 threads
runs: 3
build: before=/tmp/nota1273-before-app/src/native/nota.engine/build
build: after=src/native/nota.engine/build
```
</details>
