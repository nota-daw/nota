// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Nota.Engine;

namespace Nota.App;

/// <summary>A shape the instrument itself works out (an LFO and where it is now), and whether it has moved
/// since it was last drawn.</summary>
internal sealed class LivePreview(Func<float[], InstrumentLfoPreview> read, int samples)
{
    private readonly float[] _next = new float[samples];
    private InstrumentLfoPreview? _drawn;

    /// <summary>The shape last drawn.</summary>
    public float[] Samples { get; } = new float[samples];

    /// <summary>Reads it for a drawing.</summary>
    public InstrumentLfoPreview Read() => (_drawn = read(Samples)).Value;

    /// <summary>False before the first drawing: that one is already asked for.</summary>
    public bool Moved() => _drawn is { } drawn && (read(_next) != drawn || !_next.AsSpan().SequenceEqual(Samples));
}
