# Bug assessment: Linux audio crackles and drops out with pipewire-pulse

- **Slug**: issue-1385
- **Reported**: 2026-12-21
- **Status**: assessed

## Symptom

On Linux, playback crackles and drops out on a PreSonus AudioBox 1818VSL driven through
PipeWire's PulseAudio compatibility layer (pipewire-pulse 1.6.9, kernel 6.12.121). The
reporter's setup plays cleanly with Bitwig under the same configuration, so the fault is in
how Nota asks the server for its stream, not in the interface or the server alone.

## Investigation

Nota reaches Linux audio through the vendored miniaudio (0.11.25) backend selection:
`ma_context_init(nullptr, ...)` tries backends in miniaudio's default order, and on a
typical PipeWire desktop the **PulseAudio** backend answers first (through the
pipewire-pulse compatibility library), before ALSA or JACK would.

`MiniaudioOutputStream::start()`
(`src/native/nota.engine/modules/io/src/audio/drivers/MiniaudioDriver.cpp`) sets
`periodSizeInFrames` from the user's buffer setting but never sets
`ma_device_config::periods`. miniaudio then defaults `periods` to `MA_DEFAULT_PERIODS` (3).
The PulseAudio backend turns that pair into the stream's buffer attributes in
`ma_device__pa_buffer_attr_new()`:

```
maxlength = periodSizeInFrames * periods * bytesPerFrame
tlength   = maxlength / periods   (== periodSizeInFrames * bytesPerFrame)
fragsize  = maxlength / periods
```

and requests them with `MA_PA_STREAM_ADJUST_LATENCY`, letting the server re-round the
target. With three periods, the server-side rounding of `maxlength` to its own fragment
quantum, together with the three-fragment callback cadence, leaves a target the server
keeps adjusting under load; on this interface that shows up as periodic crackle and
dropouts. Bitwig's PulseAudio client negotiates a single contiguous target and does not
hit it.

The same 3-period default applies to the capture device (`MiniaudioInputStream::start()`),
so recording/monitoring on the affected interface would hit the same rounding.

Windows (WASAPI) and macOS (CoreAudio) size their buffers through their own paths and are
not affected by this issue; the WASAPI exclusive/shared behaviour is long-standing and
must not change.

## Root cause

The miniaudio device config is opened with miniaudio's default period count (3) on Linux,
which produces a PulseAudio stream target that pipewire-pulse rounds and adjusts badly for
some interfaces (PreSonus AudioBox 1818VSL reported in #1385).

## Fix direction

Ask the PulseAudio/ALSA backend for a single period (`ma_device_config::periods = 1`) on
Linux, keeping Windows at its default of 3. The period size (the user's buffer size) is
unchanged, so latency follows the user's setting as before; only the server-side stream
target shape changes.

## Affected files

- `src/native/nota.engine/modules/io/src/audio/drivers/MiniaudioDriver.cpp`
- `src/native/nota.engine/modules/io/include/nota/io/audio/MiniaudioBufferPolicy.h` (new)
- `src/native/nota.engine/modules/io/CMakeLists.txt`
- `src/native/nota.engine/tests/io/test_io.cpp`
- `CHANGELOG.md`