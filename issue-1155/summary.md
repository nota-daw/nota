# 512-frame VST3 headroom on Windows

| Commit | One-job median | Four-job median | Ratio |
| --- | ---: | ---: | ---: |
| Develop 3bb3b16d | 2.974 ms | 5.821 ms | 1.96× |
| Fix 5ea1c5f2, run 1 | 3.158 ms | 3.213 ms | 1.02× |
| Fix 5ea1c5f2, run 2 | 3.129 ms | 3.527 ms | 1.13× |
| Fix 5ea1c5f2, run 3 | 2.945 ms | 3.228 ms | 1.10× |

The threshold is 1.6×. Measurements use the same machine and fixture. Each value is the median of 100 callbacks in one run. See timing.csv for the raw summary rows and machine.txt for reproduction.
