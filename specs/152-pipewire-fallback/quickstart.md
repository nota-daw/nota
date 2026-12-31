# Quickstart: validate PipeWire availability and fallback

## Deterministic native tests

From the repository root:

```bash
cmake --build src/native/nota.engine/build --target catch2_test_io nota_header_check_nota_io -j2
ctest --test-dir src/native/nota.engine/build --output-on-failure -R '^(headers_compile|io\.)'
```

Expected coverage:

- responsive output and input: probe returns true and both streams are stopped;
- refused/missing output: probe returns false without opening input;
- missing input: probe returns false and both attempted streams are stopped;
- non-responsive stream: the fake honors the supplied deadline, returns false, and cleanup completes within the test bound;
- `selectLinuxDriver(true)` returns `pipewire`; `selectLinuxDriver(false)` returns `miniaudio`;
- factory calls consume the supplied Boolean without running another probe.

## Real-daemon checks

Run these only on a Linux host where the desired PipeWire configuration can be controlled. Each probe must finish within 2 seconds and release its streams.

1. **Responsive full-duplex server**: with at least one `Audio/Source` and one `Audio/Sink`, driver registration selects `pipewire` and enumerates devices through the existing path.
2. **Missing input**: with no usable `Audio/Source`, registration selects `miniaudio`.
3. **Missing output**: with no usable `Audio/Sink`, registration selects `miniaudio`.
4. **Refused/missing server**: with an invalid remote or empty runtime directory, registration selects `miniaudio` without hanging.
5. **Non-responsive server**: if the connection does not complete negotiation before the deadline, registration selects `miniaudio` and all probe resources are released.

These host-dependent checks supplement, rather than replace, the deterministic Catch2 scenarios.

## Final project gates

```bash
clang-format -i <all-modified-native-C++-files>
./scripts/build.sh
```

Also run strict C++20 and `clangd` checks on every modified native translation unit. No audio callback may execute the availability probe.
