# Bug Assessment — Silent sections in warped streamed clips

- **Slug**: issue-1149
- **Source**: https://github.com/nota-daw/nota/issues/1149
- **Verdict**: valid
- **Severity**: high

## Reproduction

Import a three-minute stereo MP3 or WAV into Arrangement. Build the warp cache at 120 BPM with the transport running and the source tempo set to 100 BPM. Rendering the finished cache produces sections of silence. In one MP3 run, seconds 90 through 96 were silent. Rebuilding with the transport stopped restores continuous audio.

## Cause

`ClipWarpStream` reads from the shared sample via `SampleBuffer::at`. During playback, a missed page returns zero while the streaming scheduler prepares the page. The off-thread warp renderer permanently encodes those temporary misses in the cache.

## Remediation

Give the offline warp renderer a private sequential decoder with a bounded read buffer for disk-streamed samples. Use it for time stretching and RePitch, including interpolation across read-buffer boundaries. Exercise deferred rendering with the transport running and compare the completed clip against the stopped-transport baseline. Verify playback and warp build timings.
