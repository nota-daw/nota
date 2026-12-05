# Offline streamed reads can return silence

- Slug `streaming-offline-read-silence`
- Created December 4, 2026
- [Release PR #1181 review](https://github.com/nota-daw/nota/pull/1181#discussion_r4802337081)
- Source host `github.com` (allowlisted)
- [Approved streaming work in #1050](https://github.com/nota-daw/nota/issues/1050)
- Verdict valid, severity medium

## Symptoms and reproduction

An export or a bounce that reads one streamed file from several tracks in parallel can write
silent samples. Keep the four slots of one cache set busy with live readers, then read pages of
that set that are not resident with synchronous fill allowed: some reads return zeros instead of
the file's samples.

## Root cause

`StreamingAudioSource::fillPageLocked` decodes the page, then claims a victim slot with
`claimVictimSlot`, which tries each way of the set once and gives up when every slot is pinned
by a reader at that moment. `fillPageSync` passes that failure on, and `readStereoHinted` writes
zeros. A pin lasts only two loads, so the condition is brief, but parallel offline renderers
reading the same file hit it.

## Remediation

On the synchronous path only, retry the claim until a slot comes free. No other writer can run
while `ioMu_` is held and a pin is released after two loads, so the wait is short and bounded by
the readers. The asynchronous prefetch worker keeps giving up: live playback requests the page
again on its next block. Verify with concurrent pinned readers and offline reads of a missing
page in the same set.

## Risks

The synchronous path already takes a mutex and decodes from disk, so it never runs where the
audio callback has to stay lock-free; waiting there adds only yields.
