# Bug Assessment: Linux startup crash with a saved audio device

- **Slug**: issue-1143
- **Created**: 2026-11-30
- **Source**: https://github.com/nota-daw/nota/issues/1143 (fetched through the GitHub API, host `github.com`, allowlisted)
- **Verdict**: valid
- **Severity**: high. The crash prevents Nota from opening on the affected builds.

## Report

After the native engine refactor in #1128, Nota exits with `SIGSEGV` on Linux
before showing its main window. Both Debug and Release app builds produced the
same native backtrace on the reported installation of GCC 16.2.1.

## Symptom

On startup, the app queries the device corresponding to its saved audio input
UID. The process crashes in `free()` during `nota_audio_effective_input_uid`.

## Reproduction

1. Build the affected revision with GCC 16.2.1 and optimized native code.
2. Start Nota with an `audio.json` containing the UID of an available input.
3. Observe the startup crash. A driver probe with a 512-character UID reproduces
   the failure for both input and output with `-O2` and `-O3`.

## Suspected Code Paths

- `src/managed/Nota.App/App.axaml.cs` calls `InputSetupAccess.Push` during startup.
- `src/native/nota.engine/modules/c_abi/src/nota_engine_audio.cpp` queries the effective input or output UID through the audio driver registry.
- `src/native/nota.engine/modules/io/src/audio/drivers/MiniaudioDriver.cpp` resolves the configured UID against the enumerated devices.

## Root Cause Hypothesis

Disassembly and the crash dumps show that GCC 16.2.1 compiles the matching branch
of `MiniaudioDriver::effectiveDeviceUid()` to copy a 512-character
`std::string_view` into a 15-character inline buffer. The generated code omits
the heap allocation for `std::string(uid)`. The driver probe passes with
`-fno-tree-vrp`, with GCC at `-O0`, and with Clang at `-O3`.

## Proposed Remediation

Return the matching owning string already computed by `idToUid()`. This keeps
the IDs byte for byte and preserves default selection when the configured
device is missing. The work stays on the control path and uses the existing C ABI.

Update the miniaudio driver and the unreleased changelog. Keep the existing
connected-input smoke coverage and add a connected-output check to
`tests/Nota.SmokeTest/LinuxDesktopTests.cs`. Run the isolated driver probe for
selected, default, and unavailable devices in both directions. Verify desktop
startup with a copy of the saved audio configuration.

## Risks & Considerations

- Device enumeration depends on access to the host audio service. The isolated
  probe exercises the driver with a deterministic device list.
- Validate a build made with the affected compiler and optimization level.
