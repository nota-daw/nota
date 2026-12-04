# Bug Fix: Linux startup crash with a saved audio device

- **Slug**: issue-1143
- **Fixed**: 2026-11-30
- **Assessment**: [Bug assessment](assessment.md)
- **Status**: applied

## Summary

The miniaudio driver now returns the owning UID it already generated while
matching the saved device. This avoids the affected GCC 16 string construction
and keeps the saved device selection and fallback behavior.

## Changes

| File | Change |
|------|--------|
| `src/native/nota.engine/modules/io/src/audio/drivers/MiniaudioDriver.cpp` | Return the computed UID for the matching device. |
| `tests/Nota.SmokeTest/LinuxDesktopTests.cs` | Check that an enumerated output UID survives the setter and effective UID getter. |

## Tests Added or Updated

- The Linux desktop smoke test exercises the selected-output path when an output
  is available. The existing multi-input test covers the selected-input path.
- The isolated driver probe checks the selected, default, and unavailable cases
  for both input and output.

## Local Verification

- GCC 16.2.1 Release driver probe passed all six cases.
- The changed driver compiled with strict warnings in each preset's compile mode.
- `clang-format`, `clangd`, and the native header test passed.

## Deviations from Assessment

The implementation follows the assessment.
