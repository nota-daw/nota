<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Offline read eviction (#1050)

## Report and reproduction
Windows jobs 155188429654 and 155212490418 each found one wrong sample pair in 20,000 reads in "Media: Offline reads while slots are pinned". Confirmed bug, medium severity. A successful decode can still yield silence in an export.
## Suspected code paths and root cause
StreamingAudioSource::fillPageSync releases ioMu_ before readStereoHinted or at copies PCM. A prefetch or another synchronous miss can evict the page before the second lookup. Waiting for an unpinned victim only protects publication.
## Proposed remediation
Keep ioMu_ across synchronous fill and sample lookup in StreamingAudioSource.cpp. Split the private helper in StreamingAudioSource.h so warming still locks per page. Exercise concurrent single-channel and stereo offline misses in test_media_shared.h.
## Risks and considerations
Preserve lock-free hits, live misses, decoder errors and per-page locking. Stress runs alone cannot guarantee a particular thread schedule.
## Open questions
None.
