# Bug Assessment: Audio Unit insert crash

- **Slug**: au-insert-crash
- **Created**: 2026-12-30
- **Source**: pasted text, #1586
- **Verdict**: valid
- **Severity**: high — process termination can lose unsaved work.

## Report and symptom

Adding an AU plug-in on macOS quits Nota unexpectedly.

## Reproduction

1. Launch Nota on macOS with Massive or Reaktor 6 installed.
2. Add the Audio Unit instrument to a track.
3. Expect a loaded device. The crash reports show a dispatch queue assertion in HIToolbox.

## Suspected Code Paths

PluginLoader::run calls JuceHostBackend::preloadBinary on a worker.
PluginHost_mac.mm calls AudioComponentInstanceNew and disposes the temporary instance.

## Root Cause Hypothesis

High confidence. Both instruments initialize keyboard input services from their factory.
The worker violates the main queue requirement. A separate Splice Sounds report shows
a message bus crash and does not establish the same cause.

## Proposed Remediation

Remove AU instantiation from JUCE binary preload and delete the unused MacBridges helper.
Use the existing main-thread finish step. Add a factory probe to the native pluginhost
tests and check loaded device states in the real AU smoke test.

## Risks & Considerations

Cold AU initialization can take longer on the main thread. Keep queueing, cancellation,
freeze tracking, the C ABI and the other formats unchanged.
