// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Editing;

/// <summary>
/// A clip's warp markers while they are edited: as the clip holds them, and as an edit shows them
/// before it is committed. A marker keeps its place in the source. What moves is its beat.
/// </summary>
public sealed class WarpMarkers
{
    private const double Gap = 1e-3;   // beats a marker keeps from its neighbours
    private readonly List<(double Src, double Beat)> _live = new();

    /// <summary>The markers as shown.</summary>
    public IReadOnlyList<(double Src, double Beat)> Live => _live;
    public int Count => _live.Count;
    /// <summary>The markers as the clip holds them.</summary>
    public double[] Src { get; private set; } = [];
    public double[] Beat { get; private set; } = [];

    /// <summary>The first and the last marker are the ends of the warp. They are not edited.</summary>
    public bool IsInner(int index) => index > 0 && index < _live.Count - 1;

    /// <summary>The marker on this source frame, or -1.</summary>
    public int IndexOfSource(double src) => _live.FindIndex(m => m.Src == src);

    public bool Holds(double[] src, double[] beat) => Src.AsSpan().SequenceEqual(src) && Beat.AsSpan().SequenceEqual(beat);

    public void Load(double[] src, double[] beat)
    {
        (Src, Beat) = (src, beat);
        Restore();
    }

    /// <summary>Shows the clip's own markers again.</summary>
    public void Restore()
    {
        _live.Clear();
        for (int i = 0; i < Src.Length; i++) _live.Add((Src[i], Beat[i]));
    }

    /// <summary>True when the shown beats differ from the clip's, marker by marker.</summary>
    public bool IsRetimed
    {
        get
        {
            if (_live.Count < 2 || _live.Count != Beat.Length) return false;
            for (int i = 0; i < _live.Count; i++) if (_live[i].Beat != Beat[i]) return true;
            return false;
        }
    }

    /// <summary>Moves an inner marker, kept between its neighbours however close they are.</summary>
    public void Move(int index, double beat)
    {
        double before = _live[index - 1].Beat, after = _live[index + 1].Beat, gap = Math.Min(Gap, (after - before) / 4);
        _live[index] = (_live[index].Src, Math.Clamp(beat, before + gap, after - gap));
    }

    /// <summary>Adds a marker on the source that sounds at <paramref name="beat"/>, so nothing moves. False outside the warp or on a marker.</summary>
    public bool Add(double beat)
    {
        for (int i = 0; i + 1 < _live.Count; i++)
        {
            var (a, b) = (_live[i], _live[i + 1]);
            if (beat <= a.Beat || beat >= b.Beat) continue;
            _live.Insert(i + 1, (a.Src + (b.Src - a.Src) * ((beat - a.Beat) / (b.Beat - a.Beat)), beat));
            return true;
        }
        return false;
    }

    public void RemoveAt(int index) => _live.RemoveAt(index);

    /// <summary>Shows the same markers at other beats.</summary>
    public bool Preview(double[] beats)
    {
        if (beats.Length != _live.Count) return false;
        for (int i = 0; i < beats.Length; i++) _live[i] = (_live[i].Src, beats[i]);
        return true;
    }

    /// <summary>Gives a segment the tempo <paramref name="bpm"/>: its source stays, and every later marker moves along.</summary>
    public bool Retime(int segment, double bpm, double sampleRate)
    {
        if (segment < 0 || segment + 1 >= _live.Count || sampleRate <= 0 || !(bpm > 0)) return false;
        double source = _live[segment + 1].Src - _live[segment].Src;
        if (source <= 0) return false;
        double delta = Math.Max(0.05, bpm * source / (60.0 * sampleRate)) - (_live[segment + 1].Beat - _live[segment].Beat);
        for (int j = segment + 1; j < _live.Count; j++) _live[j] = (_live[j].Src, _live[j].Beat + delta);
        return true;
    }
}
