// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.App;

// PCM and metadata belong to one editor build, for both tracks and rack chains.
internal sealed record SamplerSource(long Id, int Root, float[] Samples, int Channels, long Frames, double Rate, string Name)
{
    public bool Loaded => Frames > 1;
    public double Duration => Rate > 0 ? Frames / Rate : 0;

    internal static SamplerSource Read(ISamplerAccess access, AudioIo audio, SampleProvenance? names)
    {
        if (!access.Info(out long id, out int root) || id == 0 || !audio.TryGetSampleInfo(id, out var info))
            return new(id, root, Array.Empty<float>(), 1, 0, 0, "");
        return new(id, root, audio.ReadSample(id), Math.Max(1, info.Channels), info.Frames, info.SampleRate,
            info.Frames > 1 ? names?.GetName(id) ?? "" : "");
    }
}
