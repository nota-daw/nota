# Hosted adapter cost (smoke test HOSTED_* metrics, #1214)

Same machine and session as summary.md; develop 84baaef9 vs this PR. One full smoke run each.
Milliseconds per callback (median / p95).

| Workload | Before | This PR |
|---|---:|---:|
| 56-channel VST3 instrument, 128-frame callbacks | 0.081 / 0.100 | 0.100 / 0.112 |
| 56-channel VST3 instrument, 8192-frame callbacks | 4.33 / 5.03 | 5.84 / 6.39 |
| 56-channel VST3 insert, 128-frame callbacks | 0.084 / 0.099 | 0.105 / 0.134 |
| 56-channel VST3 insert, 8192-frame callbacks | 4.28 / 4.42 | 6.24 / 6.75 |
| Four heavy VST3 tracks, offline, parallel | 1.012 / 1.525 | 1.028 / 1.907 |
| Four heavy VST3 tracks, device, parallel | 2.026 / 2.577 | 2.025 / 2.636 |
| 512-frame headroom, four jobs | 4.256 / 4.698 | 4.309 / 4.526 |
