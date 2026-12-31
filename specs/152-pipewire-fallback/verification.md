# Verification: PipeWire availability and fallback

## Deterministic tests

- The new test target first failed for the expected reason: `PipewireDriverAvailability_linux.h` did not exist.
- Latest targeted native run: **8/8 tests passed** — `headers_compile`, injected and production Linux selection, responsive full-duplex, expired deadline, missing directions, controlled timeout, and quantum fallback.
- Latest targeted Clang ASan+UBSan run: **8/8 tests passed** with strict warnings enabled.
- The production integration test verifies the full-duplex invariant through `AudioDriverRegistry` and real enumerated UIDs; on this host it selects PipeWire and finds both `pw:` input and output devices.
- Strict GCC C++20 syntax check with `-Werror`, conversion, sign-conversion, old-style-cast, shadow, and non-virtual-dtor warnings: passed for all modified production translation units.
- `clangd --check`: **0 errors** for the API, availability, driver, Linux selection, and test translation units.
- A persistent quantum-policy test covers negotiated-value precedence, current-quantum fallback, configured fallback, and overflow rejection.

## Real backend audiocheck

An isolated managed probe using the same assertions as `--audiocheck` passed on the host:

- selected effective devices: `pw:53` output and `pw:54` input;
- negotiated sample rate: **48000 Hz**;
- negotiated buffer size: **2048 frames**;
- result: **AUDIOCHECK PASSED**.

The first runner invocation exposed a real bug: `bufferFrames()` returned 0 because output start waited only for `SPA_PARAM_Format`, while no `SPA_PARAM_Buffers` arrived. The final code queries the current quantum with RT-safe `pw_stream_get_time_n()` and also records the actual size in `renderInto()`. The runner was not repeated because it executes unrelated static checks before parsing `--audiocheck`; only the isolated equivalent was used for the final verification.

## Environment and scope limits

- `./scripts/build.sh` was started but stopped at the user's request to run only modification-related smoke tests. No claim is made that the full build completed.
- GCC `dev-asan` could not link because `libasan` is absent. A Clang ASan+UBSan build was used instead; all targeted tests passed.
- The full pre-existing ASIO suite reports leaks in `AsioSession` and `FakeAsioDriver`, files not modified by this task. These are outside this feature's scope and are not hidden or disabled.
- `../nota-docs` is absent, so EN+RU manual pages could not be updated or built. See `documentation-gaps.md`.
