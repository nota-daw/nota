# Data Model: PipeWire availability probe

## ProbeDeadline

- Type: `std::chrono::steady_clock::time_point`.
- Meaning: the single absolute deadline shared by output and input negotiation.
- Production value: probe start + 1 second.
- Rules: the same value is passed to both internal `startForAvailability()` calls; it is never recomputed between directions.

## StreamProbe

- Participants: one output stream and one input stream.
- Output transition: `idle -> starting -> running -> stopped`, or `idle -> starting -> stopped` on failure.
- Input transition: same lifecycle, started only after output has stopped successfully.
- Cleanup rule: `stop()` is called after every started or failed stream attempt; normal C++ destruction remains a second line of defence.
- Availability rule: true only when both starts succeed before the shared deadline.

## LinuxDriverSelection

- Input: one Boolean availability result, computed once.
- `true`: construct the native PipeWire driver without another probe.
- `false`: construct the existing miniaudio driver.
- Null fallback: unchanged when neither backend can initialise a device.
- Persistence: none; runtime loss of PipeWire after selection remains handled by existing stream error paths.
