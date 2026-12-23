// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Engine;

/// <summary>Display window for the raw and smoothed modulation traces.</summary>
public readonly record struct AutoFilterLfoPreview(int Count, double Cycles, double Seconds, float Amount,
    float Phase, float Value, bool Synced, bool Stereo);
