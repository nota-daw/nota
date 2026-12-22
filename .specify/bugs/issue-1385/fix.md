# Bug fix: Linux audio crackles and drops out with pipewire-pulse

- **Slug**: issue-1385
- **Fixed**: 2026-12-22
- **Assessment**: [Bug assessment](assessment.md)
- **Status**: applied

## Summary

The miniaudio driver now opens every Linux audio device with a single period
(`ma_device_config::periods = 1`) instead of miniaudio's 3-period default. The
PulseAudio/pipewire-pulse backend derives its stream target (`maxlength`, `tlength`,
`fragsize`) from the period count; one period asks the server for one contiguous target,
which it rounds cleanly, instead of the three-fragment shape that crackled and dropped
out on the reported PreSonus AudioBox 1818VSL. Windows keeps WASAPI's long-standing
3-period behaviour.

## Changes

| File | Change | Notes |
|------|--------|-------|
| `src/native/nota.engine/modules/io/include/nota/io/audio/MiniaudioBufferPolicy.h` | added | Platform-stable period count: 1 on Linux, 3 on Windows |
| `src/native/nota.engine/modules/io/src/audio/drivers/MiniaudioDriver.cpp` | modified | Output and capture device configs set `periods` from the policy |
| `src/native/nota.engine/modules/io/CMakeLists.txt` | modified | New header registered in `NOTA_IO_PUBLIC_HEADERS` |
| `src/native/nota.engine/tests/io/test_io.cpp` | added test | Policy value is sane and platform-correct (compile-time checks) |
| `CHANGELOG.md` | modified | `[Unreleased] → Fixed` entry |

## Diff Highlights (optional)

```cpp
// MiniaudioOutputStream::start(), buildConfig():
if (cfg.bufferFrames > 0) c.periodSizeInFrames = static_cast<ma_uint32>(cfg.bufferFrames);
// One period per device on Linux (#1385) ... Windows (WASAPI) keeps its
// long-standing 3-period default.
c.periods = MiniaudioBufferPolicy::periods;
```

The period size (the user's buffer-size setting) is unchanged; only the number of periods
the server-side stream is cut into changes. The driver already reports the device's actual
block size back through `bufferFrames()`, so the engine's render buffers follow whatever
the device settles on, as before.

## Tests Added or Updated

- `IO: miniaudio buffer policy` (`catch2_test_io`): `STATIC_REQUIRE` that the period count
  is within a sane range and equals the platform value (1 on Linux, 3 on Windows). The
  device-open path itself needs real hardware and is covered by the Linux desktop smoke
  run on a machine with audio.

## Local Verification

- `catch2_test_io` passes on Linux (policy section included).
- The changed driver and the new header compile under the strict warning set.
- No screenshot or benchmark is attached: the crackle only reproduces on the reporter's
  hardware (PreSonus AudioBox 1818VSL + pipewire-pulse), which this environment does not
  have. See the PR's Testing section.

## Deviations from Assessment

The implementation follows the assessment.