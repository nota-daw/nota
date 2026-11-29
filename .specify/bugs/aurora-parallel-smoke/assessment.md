# Bug Assessment: Aurora parallel smoke check on Windows

- **Slug**: aurora-parallel-smoke
- **Assessed**: 2026-11-29
- **Verdict**: confirmed test failure
- **Source**: https://github.com/nota-daw/nota/pull/1104 (github.com, allowlisted)
- **Related issues**: #1044 for Rack and Grain presets, #1050 for the parallel render checks

The Windows smoke run recorded one failure in the Aurora 12-voice check and reported worker CPU time of 0.0 ms. macOS and Linux passed. The Windows metric uses GetThreadTimes, and the calling render thread can also complete the work itself. A short render can therefore report zero worker CPU time with the worker pool enabled. The original label claimed bit-identical PCM unconditionally, so this log alone cannot identify which assertion failed.

Keep the finite, non-silent and sample-identical output checks at zero and four workers, as for Twin and Consort. Report the actual comparison result and retain worker CPU time as diagnostic output. Also carry the existing Rack Grain info query into the reorganized engine so the PR can run against develop.
