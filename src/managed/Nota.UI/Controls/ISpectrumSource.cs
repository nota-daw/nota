// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.UI;

/// <summary>Sound that a <see cref="FilterSpectrum"/> reads while its graph is on screen.</summary>
public interface ISpectrumSource
{
    /// <summary>Whether there is sound to read at all.</summary>
    bool CanRead { get; }

    /// <summary>Samples per second.</summary>
    double SampleRate { get; }

    /// <summary>Fill <paramref name="samples"/> with the newest sound and say how many samples it wrote.</summary>
    int Read(float[] samples);
}
