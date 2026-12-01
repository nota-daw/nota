# Warp cache during playback

Three interleaved runs on an Apple M2, macOS 27.2.1, on AC power. Both engine libraries were macOS universal Release builds running as arm64. The base engine was built from `d8f91951`, whose tree equals `develop` at `01ea3a79`. The fix is `1d0a7da5`.

| Source | Transport during build | Base time | Fix time | Base silent windows | Fix silent windows |
|---|---|---:|---:|---:|---:|
| MP3 | Playing | 1,193 ms | 1,462 ms | 29 | 0 |
| MP3 | Stopped | 1,467 ms | 1,415 ms | 0 | 0 |
| WAV | Playing | 1,332 ms | 1,353 ms | 5 | 0 |
| WAV | Stopped | 1,416 ms | 1,353 ms | 0 | 0 |

All values are medians. A one-second render window counts as silent if its peak is below 0.005. The generated clip has continuous audio. The first 149 seconds of the 150-second warped result are checked, excluding its tail. The baseline MP3 build took less time during playback because it returned silence for missing streamed samples. The log also counts the additional streaming misses observed while the warp cache was built.

Generate the three-minute stereo input files:

```sh
ffmpeg -v error -f lavfi -i 'sine=frequency=440:sample_rate=44100:duration=180' -ac 2 -c:a libmp3lame -q:a 2 probe.mp3
ffmpeg -v error -f lavfi -i 'sine=frequency=440:sample_rate=44100:duration=180' -ac 2 -c:a pcm_s16le probe.wav
python3 run-comparisons.py /path/to/base/libnota_engine.dylib /path/to/fix/libnota_engine.dylib > results.csv
```

The general engine control was `scripts/bench-engine.sh -r 3` with `NOTA_BENCH_SCENARIOS='audio 1 offline'`. Median wall time for bouncing one audio track was 7.8 ms per second before and 7.9 ms afterward. See `engine-results.csv` for the individual runs.
