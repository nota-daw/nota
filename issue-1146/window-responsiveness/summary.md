# Arrangement waveform after MP3 import

Three interleaved runs on Apple M2, macOS 27.2.1, on battery power. Both universal Release builds ran as arm64. The baseline was `dc0a754d`, the first revision of PR #1147. The follow-up is the revision that adds the streamed waveform overview. The C ABI harness exercises the exact waveform call made before the follow-up and the overview call made afterward.

| MP3 length | Warm decode before | Warm decode after | Arrangement waveform before | Arrangement waveform after | Synchronous page reads before | Synchronous page reads after |
|---|---:|---:|---:|---:|---:|---:|
| 65 s | 52.48 ms | 29.77 ms | 55.23 ms | 0.52 ms | 355 | 0 |
| 130 s | 104.36 ms | 59.19 ms | 59.91 ms | 0.53 ms | 736 | 0 |

To reproduce, generate input for each duration with `ffmpeg -v error -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=130' -ac 2 sine-130.mp3`. Run `python3 nota-1146-ui-bench.py /path/to/libnota_engine.dylib /path/to/sine-130.mp3 MODE` in a separate process for each build. Use `0` for the baseline and `256` for the follow-up. The final CSV column counts synchronous reads caused by the Arrangement waveform query. The harness measures native call times and does not measure GUI frame times.
