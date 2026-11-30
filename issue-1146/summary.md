# Issue 1146 benchmarks

Machine: Apple M2, macOS 27.2.1, battery power. Three interleaved runs, median below. Release builds: before refactor `43df994c`, before fix `00552507`, fix `dc0a754d`. Before and pre-refactor builds target arm64; the fix build is universal. The import input is a generated 65-second, 48 kHz stereo MP3. The pre-refactor native sample analysis crashes with this streamed input, so it is omitted and the other stages use `NOTA_SKIP_ANALYSIS=1`.

| Stage, ms | Before refactor | Before fix | Fix |
|---|---:|---:|---:|
| Decode | 27.7 | 27.2 | 27.9 |
| Waveform | 35.6 | 3923.4 | 37.1 |
| Analysis | crashed | 7797.8 | 133.1 |
| Warp | 446.5 | 4307.5 | 485.6 |

Generate the input with `ffmpeg -v error -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=65' -ac 2 sine-65.mp3`, then run `python3 import-bench.py /absolute/path/to/libnota_engine.dylib /absolute/path/to/sine-65.mp3`. Prefix the pre-refactor command with `NOTA_SKIP_ANALYSIS=1` to exercise the other stages. Execute each build in a separate process and interleave three runs. See `import-results.csv` for every run.

The playback and bounce measurements are from `scripts/bench-engine.sh` with `NOTA_BENCH_SCENARIOS='idle;audio 1 offline;audio 1 rt'` and `-r 3`. See `engine-results.csv` and `engine-summary.md` for raw rows, medians and hardware details. Charts use the same medians. Benchmark runs were made on battery power.

The added MP3 seek parity test passes with the fix and fails against `00552507` at the sample comparison.
