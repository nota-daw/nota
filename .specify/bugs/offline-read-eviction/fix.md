<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Offline read eviction fix (#1050)

## Summary and changes
StreamingAudioSource now holds ioMu_ from the offline cache-miss recheck through copying the sample or stereo pair. ensurePageLocked handles residency and decoding. fillPageSync still acquires the lock for window warming. The normal lookup supplies the slot hint. Cache hits and live misses keep their existing lock-free paths.

## Tests added or updated
The pinned-slot test now runs an offline channel reader alongside the stereo reader and 15 live readers. Each offline reader compares 20,000 reads against decoded PCM.

## Local verification
The enhanced test exposed both failures on the original code and passed with the fix. See [verification](test.md).

## Deviations and follow-ups
None.
