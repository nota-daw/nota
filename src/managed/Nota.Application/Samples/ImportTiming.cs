// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application.Samples;

public static class ImportTiming
{
    // A converted clip follows its displayed (possibly warped) length. A placeholder
    // has no displayed duration yet and uses the source at the current project tempo.
    public static double Length(double displayed, long frames, double sampleRate, double bpm)
        => displayed > 0 ? displayed : frames / sampleRate * bpm / 60.0;

    public static double BeatsPerFrame(double beats, int frames) => frames > 0 ? beats / frames : 0;

    // One-shots keep both their duration and pitch. An unindexed file uses the
    // decoder's measurement, while a long take keeps its indexed tempo.
    public static (double Tempo, int Semitones) Adjustments(SampleInfo? sample, double measured,
        bool warpLoops, MusicalKey? matchKey)
    {
        double tempo = sample switch
        {
            null => measured,
            { Kind: SampleKind.OneShot } => 0,
            { Kind: SampleKind.Loop } when !warpLoops => 0,
            _ => sample.Bpm,
        };
        int shift = matchKey is { } project && sample is { Kind: not SampleKind.OneShot, Key: { } key }
            ? key.SemitonesTo(project) : 0;
        return (tempo, shift);
    }
}
