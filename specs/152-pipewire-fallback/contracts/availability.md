# Internal Contract: PipeWire availability

This contract is private to `modules/io/src/`; it adds no public installed header, C ABI, managed API, persistence, or Settings surface.

## Stream entry points

```cpp
bool PipewireOutputStream::startForAvailability(
    RenderCallback render, const OutputStreamConfig& cfg, ProbeDeadline deadline);
bool PipewireInputStream::startForAvailability(
    InputCallback callback, double preferredRate, ProbeDeadline deadline);
```

- Both entry points reuse the normal start implementation and cleanup.
- They skip only device enumeration and native capture-format discovery.
- They negotiate a wildcard stream and honor the caller's absolute deadline.
- Normal public `IAudio*Stream::start()` behavior is unchanged.

## Probe sequence

```cpp
template <typename OutputStream, typename InputStream>
bool probePipewireStreams(OutputStream& output, InputStream& input, ProbeDeadline deadline);
```

1. Start output with a silent stereo render callback and stop it.
2. If output fails, stop it and return false without opening input.
3. Start input with a no-op callback and stop it.
4. If input fails, stop it and return false.
5. Return true only after both directions succeeded.

The template allows deterministic fake-stream tests without changing the production sequence.

## Selection

```cpp
bool isPipewireAvailable() noexcept;
std::shared_ptr<const IAudioDriver> selectLinuxDriver(bool pipewireAvailable);
std::shared_ptr<const IAudioDriver> createPipewireDriver(bool alreadyAvailable);
```

- `isPipewireAvailable()` evaluates the real streams once and converts exceptions to `false`.
- `createLinuxDriver()` computes the Boolean once and delegates to `selectLinuxDriver()`.
- `createPipewireDriver(bool)` consumes an already-computed result and never probes again.
- The no-argument `createPipewireDriver()` evaluates availability once for direct callers.

## Buffer reporting

`PipewireOutputStream::bufferFrames()` uses the negotiated value when present, then the current quantum from RT-safe `pw_stream_get_time_n()`, then the configured value. `renderInto()` records the actual process size as a fallback for older libraries. The getter takes no PipeWire loop lock because the engine may read latency on its audio thread.
