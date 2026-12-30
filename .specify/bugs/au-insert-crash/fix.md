# Bug Fix: Audio Unit insert crash

- **Slug**: au-insert-crash
- **Fixed**: 2026-12-30
- **Assessment**: [assessment.md](assessment.md)
- **Status**: applied

## Summary

The loader still queues Audio Units, but only the normal message-thread load constructs
an instance. This also avoids disposing a throwaway instance while its callbacks may be queued.

## Changes

| File | Change |
|---|---|
| JuceHostBackend.cpp | Keep binary preload for VST3 only in the JUCE backend. |
| MacBridges.h, PluginHost_mac.mm | Remove the AU preload bridge and its identifier parser. |
| CHANGELOG.md | Document the macOS fix for #1586. |

## Tests added or updated

- tests/pluginhost/test_pluginhost.cpp and CMakeLists.txt register a process-local AU factory
  and check that preload never enters it. The old library failed both preload assertions.
- HostedRenderPoolTests.cs checks that each Apple AU effect loads before comparing audio.
  A bypassed chain could previously produce matching dry audio.

## Local checks

The smoke project compiled and clangd reported no errors on the four edited native files.
See [verification](test.md) for runtime checks.

## Deviations from assessment

None.
