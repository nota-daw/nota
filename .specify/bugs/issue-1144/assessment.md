# Aurora worker timing in the Windows parity check

- Scope [approved issue #1144](https://github.com/nota-daw/nota/issues/1144)
- Verdict valid
- Source GitHub, an allowlisted host

The test renders 48 blocks and uses the Windows thread CPU accounting delta to verify worker participation. This short measurement can report zero even when four-thread PCM is finite, audible, and identical to the serial render. The old test label also reports parity regardless of the comparison result.

Sustain the same 12 voices across a longer measurement window. Keep the positive worker-time requirement and report PCM validity, parity, and the unrounded worker delta independently.
