# Research: PipeWire availability and miniaudio fallback

## Decision: probe the real stream path

- **Decision**: implement availability by opening and closing one output stream and one input stream through the existing PipeWire stream implementation. Output uses a silent render callback; input uses a no-op callback. Any failure selects miniaudio.
- **Rationale**: this proves the daemon connection, format negotiation, playback path, and capture path. It directly implements the clarified requirement for at least one usable `Audio/Sink` and one usable `Audio/Source`, rather than inferring usability from registry entries.
- **Alternatives considered**: a registry-only probe was rejected because it duplicates device filtering and does not prove that streams can actually be negotiated. Calling the current public `start()` methods unchanged was also rejected because their 3-second waits and input device enumeration are not suitable for a bounded availability probe.

## Decision: share one deadline and the existing stream machinery

- **Decision**: add internal `startForAvailability()` entry points that call the same implementation as normal `start()`. A shared `steady_clock::time_point` deadline is passed through `PipewireStreamBase::waitForFormat()`. Normal starts retain their existing 3-second negotiation timeout and device/native-format resolution.
- **Rationale**: the probe reuses stream creation, SPA format building, connection, negotiation, error handling, and cleanup instead of maintaining a second PipeWire implementation.
- **Implementation constraint**: probe mode alone skips device enumeration and the native capture-format query. Wildcard streams are sufficient to prove that a default output and input can negotiate. Precise waits use `pw_thread_loop_get_time()` and `pw_thread_loop_timed_wait_full()`; the production probe requires both entry points. Normal starts retain a legacy wait fallback for older libraries.
- **Alternatives considered**: changing `OneShotCore` and all enumeration to a threaded loop was rejected as a broader, riskier refactor with hook-locking implications.

## Decision: make the probe reusable and deterministic to test

- **Decision**: put the output-then-input sequence in a small header template, `probePipewireStreams(output, input, deadline)`. Production instantiates it with the real stream classes; Catch2 tests instantiate it with fake classes exposing the same two internal methods.
- **Rationale**: responsive, refused, timeout, missing-input, and missing-output scenarios can be tested without audio hardware or a running daemon. The tests also verify the shared deadline and `stop()` on every path.
- **Alternatives considered**: a large virtual interface hierarchy was rejected as unnecessary runtime and reading overhead for this internal probe.

## Decision: pass the availability result through selection and factories

- **Decision**: `createLinuxDriver()` evaluates `isPipewireAvailable()` once and passes the Boolean to `selectLinuxDriver()`. The selected PipeWire factory receives that already-computed result; it does not probe again. Direct calls to the no-argument PipeWire factory evaluate the same availability function once.
- **Rationale**: this satisfies FR-005 and avoids duplicate connections during driver registration. `selectLinuxDriver(bool)` provides a deterministic test seam for both factory outcomes.
- **Alternatives considered**: a process-wide cached Boolean was rejected because it can become stale and makes test order significant.

## Decision: require both audio directions

- **Decision**: output failure or input failure makes availability false. Output is probed first so a missing playback path avoids an unnecessary capture attempt.
- **Rationale**: this is the user-selected option 3. Target machines are intended for music production and should have inputs; observed miniaudio problems concern input audio, so capture availability is part of selection.
- **Alternatives considered**: requiring only one direction or only an output was explicitly rejected by the user.

## Decision: report the actual quantum without SPA_PARAM_Buffers

- **Decision**: `bufferFrames()` first uses an already negotiated value, then queries `pw_stream_get_time_n()` for `pw_time.size`, and finally falls back to the configured size. `renderInto()` also records the actual buffer size on every process callback.
- **Rationale**: the host negotiation emitted `SPA_PARAM_Format` but no `SPA_PARAM_Buffers`, so waiting for that parameter caused a false timeout and an immediate reader could observe zero. `pw_stream_get_time_n()` is explicitly RT-safe, which preserves AR-6 when latency is read on the engine audio thread; no loop lock is taken in the getter.
- **Alternatives considered**: requiring `SPA_PARAM_Buffers` was rejected because the parameter is not guaranteed to arrive. Waiting for the first process callback without a synchronized size query left a startup race.

## Verification boundary

- Deterministic Catch2 coverage uses fake streams for all availability outcomes and real factories for selection IDs.
- Real-daemon validation remains a quickstart scenario because its result depends on the host's PipeWire configuration and attached devices.
- No new C ABI or managed API is exposed. Existing native header checks, strict builds, `clangd`, IO tests, and the full smoke build remain required.
