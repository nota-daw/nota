// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Samples;

namespace Nota.Infrastructure;

/// <summary>Maps a decoded file's measurements to the sample index's analysis model.</summary>
public static class EngineSampleAnalysis
{
    public static SampleAnalysis? ToApplication(this Nota.Engine.SampleAnalysis? value) => value is null ? null
        : new SampleAnalysis(value.DurationSeconds, value.SampleRate, value.Channels, value.Bpm,
            value.KeyTonic, value.KeyMode, value.KeyConfidence, value.TailRatio, value.PeakDb, value.RmsDb,
            value.Timbre.ToArray());
}
