# Fix for warped clip split instructions

Issue #1129 and PR #1141.

The ordinary audio split now constructs both copies directly in the reserved replacement vector. The carve helpers still apply the existing warp-window, source-region, and ADSR rules. Their value-returning wrappers retain the behavior used by other edit paths. The retained-timing split and performance thresholds are unchanged.

Clang-format and git diff --check passed. The Windows build and Linux instruction-count verification are tracked in test.md.
