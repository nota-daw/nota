# Arrangement MIDI repeat benchmark

- Windows x64 Release builds on AMD Ryzen 9 7900X 12-Core Processor.
- Base: a652aa72. Feature: 57cd1238.
- 16 instrument tracks with the same four-note, two-beat pattern. Each track contains 32 manually placed copies on the base or one 32-repeat clip on the feature branch.
- Median of five interleaved runs. Each run warms up for one second, seeks to the beginning, then times twelve seconds of offline playback in 480-frame stereo blocks at 48 kHz and 120 BPM. Lower is better.
- This benchmark measures offline MIDI scheduling and rendering. Audio loops and realtime underruns are tracked separately in #1163.

| Arrangement | Median render time (ms) |
| --- | ---: |
| Before, independent clips | 42.276 |
| After, looped clips | 40.96 |

To reproduce, build the included harness separately against each revision’s Nota.App project in Release and run it with the matching native DLLs and arguments "before bench" or "after bench".
