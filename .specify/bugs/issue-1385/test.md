# Test plan: Linux audio crackles and drops out with pipewire-pulse

- **Slug**: issue-1385
- **Status**: documented

## Automated coverage

- `src/native/nota.engine/tests/io/test_io.cpp` — `IO: miniaudio buffer policy`:
  compile-time checks that `MiniaudioBufferPolicy::periods` is within a sane range
  (1..4) and equals the platform value: 1 on Linux, 3 on Windows. This guards the value
  the driver hands to every `ma_device_init()` against accidental edits.
- The existing `IO: Audio registry and null driver` and config-store tests are unaffected
  (the policy does not touch the null driver or the saved config).

## Hardware verification (reporter / maintainer)

The crackle reproduces only on the reporter's hardware (PreSonus AudioBox 1818VSL behind
pipewire-pulse 1.6.9), which the development environment does not have. Verification on
such a machine:

1. Build and run Nota on Linux with pipewire-pulse; open Settings → Audio.
2. Play a project that previously crackled; listen for crackle and dropouts over a few
   minutes, including track switching and scrubbing.
3. With miniaudio's log enabled (`NOTA_AUDIO_LOG=1` or the engine log), confirm the
   `[PulseAudio] Playback actual attr:` line shows `maxlength` equal to the requested
   period size (one period) and that the engine's reported block size matches the buffer
   setting.
4. Regression check on another Linux machine without the interface (or with the default
   sink): playback, recording and monitoring still start and run.

## CI coverage

- `catch2_test_io` runs in the Linux CI job; the new section executes there.
- The Linux desktop smoke run (`--linux-desktop`) exercises engine start with a working
  audio output where one exists.