// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How the clip editors' rulers write a time inside an envelope, and how a typed one is read back
// (specs/146, #116, FR-023): bars.beats.16ths of the song, or a time while the rulers show time.
// Free of Avalonia so the smoke test can link it.

using System;

namespace Nota.App;

/// <param name="Origin">The song beat where the clip starts.</param>
/// <param name="Scale">Song beats per clip beat.</param>
internal readonly record struct EnvelopeRuler(double Origin, double Scale, double Bpm, int BeatsPerBar)
{
    private bool InTime => RulerDisplay.ShowTime && Bpm > 0;

    public string Write(double beat, IFormatProvider culture)
    {
        double song = Origin + beat * Scale;
        return InTime ? RulerLabels.Time(RulerLabels.Seconds(song, Bpm), 0.001, culture) : BeatText.Position(song, BeatsPerBar, culture);
    }

    /// <summary>A typed position as a beat of the clip, or null when it does not read as one.</summary>
    public double? Read(string typed)
        => (InTime ? Beats(typed) : BeatText.ParsePosition(typed, BeatsPerBar)) is { } song && Scale > 0 ? (song - Origin) / Scale : null;

    /// <summary>A typed length in beats of the clip, or null.</summary>
    public double? ReadLength(string typed)
        => (InTime ? Beats(typed) : BeatText.ParseDuration(typed, BeatsPerBar)) is { } length && Scale > 0 ? length / Scale : null;

    private double? Beats(string typed) => RulerLabels.ParseTime(typed) is { } seconds ? RulerLabels.BeatsAt(seconds, Bpm) : null;
}
