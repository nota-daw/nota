**Export and freeze render time** — ms per second of audio, median. Lower is faster.

| | Develop | Original | Updated |
|---|---:|---:|---:|
| 16 synth tracks · 8192-frame chunks | 6.5 | 6.3 | 6.4 |
| 16 pitch bend tracks · 8192-frame chunks | 9.1 | 9.4 | 8.4 |

**CPU work during an export** — CPU ms per second of audio, median. Lower uses less energy.

| | Develop | Original | Updated |
|---|---:|---:|---:|
| 16 synth tracks · 8192-frame chunks | 53.1 | 68.8 | 46.1 |
| 16 pitch bend tracks · 8192-frame chunks | 71.8 | 82.0 | 88.3 |

<details><summary>Machine and builds</summary>

```
Windows x64 Release, AMD Ryzen 9 7900X, 24 logical processors
Each build runs 12 times per scenario. All six build orders repeat twice.
before = develop 59d13db
after = initial PR 9cec863
fixed = follow-up 5723bc2
```
</details>
