# Bug Assessment: Range edits alter tempo-mapped audio

- **Slug** pr-1141-retained-range
- **Created** 2026-12-01
- **Source** GitHub review, github.com, allowlisted. [PR #1141 review](https://github.com/nota-daw/nota/pull/1141#discussion_r4750505748)
- **Verdict** Valid
- **Severity** High

## Symptom

Deleting or overwriting part of a tempo-mapped warped clip can change playback in the surviving portions.

## Reproduction

1. Reverse a warped audio clip and commit tempo mapping that changes its displayed beat span.
2. Delete or overwrite an interior range.
3. Compare the retained timing and rendered samples on both sides of the cut with the original render.

## Root cause

With high confidence, `audioOverwriteRange` passes current-grid offsets to carvers that expect offsets in the original warp window. Publication also invalidates retained timing when the carvers change clip geometry without refreshing its retained snapshot.

## Proposed remediation

Share a retained-timing carve between overwrite and split. Convert cut boundaries through seconds to the original clock, capture the retained timing of each remainder, and slice usable warp caches at the same sample boundaries used by playback. Cover range delete and overwrite through the smoke test.
