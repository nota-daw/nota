# Bug Fix — Silent sections in warped streamed clips

- **Slug**: issue-1149
- **Assessment**: ./assessment.md
- **Status**: applied

The offline warp cache builder now opens a private decoder for streamed sources. Two bounded read blocks keep the neighboring samples available for RePitch interpolation. The stretcher also reads through this decoder. Both modes can read complete PCM while playback is active and avoid relying on the playback page cache.

The smoke test compares all rendered samples across 37 seconds of a 45-second streamed WAV for Complex and RePitch, with the warp built once while playing and once while stopped. Both comparisons fail against the base engine and match exactly with the fix.
