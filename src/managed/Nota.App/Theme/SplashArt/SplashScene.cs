// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The splash art's scene (specs/150): what SplashArtComposer makes of a version and what
// SplashArtView draws — fades on the ground and a bundle of thin lines over them. It names
// track colours, not colour values, so it is theme-free: the same scene re-tints with the
// theme, and the smoke test can compare two scenes for equality. No Avalonia types here —
// the smoke test links this file.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Nota.App;

internal enum SplashLayout { TextLeft, TextRight, TextBottom }

/// <summary>What the lines draw. The first eight follow the version; the last four are the
/// holiday pictures.</summary>
internal enum SplashKind { Ribbon, String, Orbit, Filter, Weave, Ripple, Envelope, Phase, Fir, Baubles, Snowflake, Garland }

internal readonly record struct SPoint(double X, double Y);
internal readonly record struct SRect(double X, double Y, double W, double H)
{
    public bool Contains(SPoint p) => p.X >= X && p.X <= X + W && p.Y >= Y && p.Y <= Y + H;
}

/// <summary>A line's colour: <paramref name="Mix"/> of the way from one track colour to another
/// (track-colour indices, 0–8).</summary>
internal readonly record struct SplashInk(int From, int To, double Mix);

internal sealed record SplashLine(EqList<SPoint> Points, SplashInk Ink);

/// <summary>A track colour fading into the ground: around <c>Start</c> when it has a radius,
/// along Start → End otherwise. Card coordinates.</summary>
internal sealed record SplashFade(int Track, double Strength, SPoint Start, SPoint End, double Radius)
{
    /// <summary>The colour's alpha at its strongest point; the agreed soft gradient.</summary>
    public const double Peak = 0.2;

    /// <summary>The fall-off, eased so the fade has no visible edge.</summary>
    public static readonly (double Offset, double Level)[] FallOff = { (0, 1), (0.25, 0.72), (0.5, 0.4), (0.75, 0.13), (1, 0) };

    public bool IsRadial => Radius > 0;
    public double Alpha(double level) => Peak * Strength * level;
}

internal sealed record SplashScene(
    string Version,
    SplashLayout Layout,
    SRect ArtRect,
    SRect TextRect,
    SplashKind Kind,
    EqList<SplashFade> Fades,
    EqList<SplashLine> Lines)
{
    public const double Width = 420, Height = 300;

    /// <summary>Every line's width, as in the About window.</summary>
    public const double LineWidth = 0.85;

    public bool IsHoliday => Kind >= SplashKind.Fir;
}

/// <summary>An immutable list with value equality, so records holding it compare by content.</summary>
internal readonly struct EqList<T> : IEquatable<EqList<T>>, IReadOnlyList<T>
{
    private readonly T[] _items;
    public EqList(IEnumerable<T> items) => _items = items.ToArray();
    private T[] Items => _items ?? Array.Empty<T>();
    public int Count => Items.Length;
    public T this[int i] => Items[i];
    public bool Equals(EqList<T> other) => Items.AsSpan().SequenceEqual(other.Items, EqualityComparer<T>.Default);
    public override bool Equals(object? obj) => obj is EqList<T> o && Equals(o);
    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach (var x in Items) h.Add(x);
        return h.ToHashCode();
    }
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => Items.GetEnumerator();
}
