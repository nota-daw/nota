**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Before refactor | Before fix | This PR |
|---|---:|---:|---:|
| Idle | 0 | 0 | 0 |
| 1 audio track | 6.7 | 6.6 | 6.7 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before refactor | Before fix | This PR |
|---|---:|---:|---:|
| 1 audio track | 8.1 | 6.9 | 7.0 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before refactor | Before fix | This PR |
|---|---:|---:|---:|
| 1 audio track | 8.1 | 6.9 | 7.0 |

<details><summary>Machine and builds</summary>

```
date: 2026-11-30T22:10:17Z
os: Darwin 27.2.0 arm64
cpu: Apple M2, 8 threads
macos: 27.2.1
runs: 3
build: last-good=/tmp/nota-1146-last-good/src/native/nota.engine/build
build: before=/tmp/nota-1146-before/src/native/nota.engine/build
build: after=/Users/rafal/Projects/daw/nota/src/native/nota.engine/build-release
```
</details>
