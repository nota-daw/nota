**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Before 775f7832 | PR 50a9d104 | Last good 3f55ccd8.  |
|---|---:|---:|---:|
| 8 Consort tracks · 64-sample buffer | 3.6 | 4.4 | 7.3 |
| 8 Pentad tracks · 64-sample buffer | 1.2 | 2.1 | 5.3 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Before 775f7832 | PR 50a9d104 | Last good 3f55ccd8.  |
|---|---:|---:|---:|
| 8 Consort tracks · 64-sample buffer | 29.0 | 36.7 | 67.2 |
| 8 Pentad tracks · 64-sample buffer | 8.0 | 17.2 | 48.9 |

**Late blocks at small buffers (heavy sessions)** — % of blocks late, median. Lower is better.

| | Before 775f7832 | PR 50a9d104 | Last good 3f55ccd8.  |
|---|---:|---:|---:|
| 8 Consort tracks · 64-sample buffer | 0.29 | 0.4 | 0.69 |
| 8 Pentad tracks · 64-sample buffer | 0.15 | 0.07 | 0.17 |

**CPU at small buffers (heavy sessions)** — % of one core, median. Lower is better.

| | Before 775f7832 | PR 50a9d104 | Last good 3f55ccd8.  |
|---|---:|---:|---:|
| 8 Consort tracks · 64-sample buffer | 5.2 | 7.5 | 11.3 |
| 8 Pentad tracks · 64-sample buffer | 3.0 | 4.3 | 6.9 |

<details><summary>Machine and builds</summary>

```
date: 2026-12-04T09:22:19Z
os: Darwin 25.6.0 arm64
cpu: Apple M4 Max, 14 threads
macos: 26.6.2
runs: 3
build: before=775f7832 (develop)
build: after=50a9d104 (fix branch)
build: last-good=3f55ccd8 (engine 0.38.4)
```
</details>
