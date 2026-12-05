# Bug Fix: Range edits alter tempo-mapped audio

- **Slug** pr-1141-retained-range
- **Fixed** 2026-12-01
- **Assessment** ./assessment.md
- **Status** Applied

Range overwrite and clip split share a retained-timing carve. Each cut is converted from the current ruler to seconds and then to the original clip clock. The surviving pieces retain their original playback edges, envelope slices, and usable warp cache samples.

| File | Change |
| --- | --- |
| `ClipHelpers.h` | Route retained range edits through the shared carve. |
| `ClipWarpOps.cpp` | Capture timing and slice mapped and flat caches in playback order. |
| `ClipArrangementOps.cpp` | Reuse the carve for retained split and keep its mapped cache fallback. |
| `TempoMappingTests.cs` | Check retained edges and rendered samples after delete and overwrite. |

The Release native build and focused tempo suite passed. The regression checks use the same public engine entry points as range delete and audio paste.
