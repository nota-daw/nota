# Verification
Passed on macOS arm64. The headless card showed a preview before playback and the
ascending eight-note test clip after stop, including two changed pitches. Smoke tests
compared each output pitch against the clip transformation at both rates and all
three distributions. Drop 100% silenced a clip at zero Chance. A separate ASan/UBSan
probe covered 120 inputs in one block, short scope buffers and reset.
