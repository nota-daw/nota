**CPU while idle and while playing** — % of one core, median. Playing = blocks paced like a 512-sample buffer at 48 kHz. Lower is better.

| | Initial Fossil | Touch revision |
|---|---:|---:|
| 8 synth tracks | 23.4 | 28.1 |

**Offline render (bounce) time** — ms per second of audio, median. Lower is faster.

| | Initial Fossil | Touch revision |
|---|---:|---:|
| 8 synth tracks | 6.8 | 8.8 |

**CPU work during an offline render** — CPU ms per second of audio, median. Lower uses less energy.

| | Initial Fossil | Touch revision |
|---|---:|---:|
| 8 synth tracks | 57.6 | 70.6 |

<details><summary>Machine and builds</summary>

```
macOS 26.6.2, Apple M4 Max, 48 kHz, 512 frames, 3 runs per build
```
</details>
