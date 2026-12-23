<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Trim waveform anchor

2026-12-19 · Valid · Medium · https://github.com/nota-daw/nota/pull/1324 (github.com, allowlisted), #1322

## Reproduction and cause

Drag the left edge of an audio clip with uneven pulses by one beat. At 45543d6f0 the first pulse follows the edge. DrawResizeWaveform uses the moving left edge and the full width. Smooth also extrapolates one beat across tempo changes.

## Remediation and risks

Share the resting waveform mapping with the preview in ArrangementView. Derive both edges from the original beat range and style. Check both directions under tempo automation, including physical-time audio. Avoid division by zero for very narrow clips.
