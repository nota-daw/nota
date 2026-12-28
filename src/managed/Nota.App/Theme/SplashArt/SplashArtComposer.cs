// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Composes the launch splash's art (specs/150). Every picture is one bundle of thin lines
// stepping between two shapes, coloured from one track colour to another, like the wave in
// the About window. The version picks the kind of line, its shape, the colours, the layout
// and the gradient behind it, so a version always gives the same picture. In the holiday
// season SplashHolidayComposer draws the lines instead. A port of the agreed mockup
// (specs/150-splash-line-art/mockup.html); the draws of the random stream keep its order.
// Pure and Avalonia-free — the smoke test links it.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nota.App;

internal static partial class SplashArtComposer
{
    private const double Tau = Math.PI * 2;
    private const int Kinds = 8;

    // Track-colour pairs whose midpoints stay clean. The first is the pair About uses.
    private static readonly (int A, int B)[] Pairs = { (3, 1), (5, 3), (6, 5), (4, 6), (1, 0), (2, 5), (7, 1), (6, 3), (4, 0) };

    [GeneratedRegex(@"^(\d+)\.(\d+)\.(\d+)")]
    private static partial Regex SemVer();

    /// <summary>The splash for <paramref name="version"/> launched on <paramref name="today"/>
    /// (local date). Any string gives a valid scene.</summary>
    public static SplashScene Compose(string version, DateTime today) =>
        IsHolidaySeason(today) ? SplashHolidayComposer.Compose(version) : Compose(version);

    /// <summary>15 December to 10 January, both included.</summary>
    public static bool IsHolidaySeason(DateTime day) => day is { Month: 12, Day: >= 15 } or { Month: 1, Day: <= 10 };

    /// <summary>The version's own picture, whatever the date.</summary>
    public static SplashScene Compose(string version)
    {
        var r = new SplashRandom(version);
        var kind = (SplashKind)KindIndex(version);
        var layout = PickLayout(r);
        var pair = r.Pick(Pairs);
        if (r.Flip()) pair = (pair.B, pair.A);
        var frame = Frame.Of(layout);

        var bundle = new Bundle(pair.A, pair.B);
        Draw(kind, bundle, r, frame.Wide);
        var fades = SplashGround.Compose(version, frame, pair.A, pair.B, null);
        return new SplashScene(version, layout, frame.Art, frame.Text, kind, fades, new EqList<SplashLine>(Fit(bundle.Lines, kind, frame)));
    }

    /// <summary>The kind steps by 3 per patch and 7 per minor version, both coprime to 8:
    /// consecutive patches always differ, and so does the next minor version up to patch 4.</summary>
    internal static int KindIndex(string version)
    {
        var m = SemVer().Match(version);
        return m.Success && uint.TryParse(m.Groups[1].Value, out var major) && uint.TryParse(m.Groups[2].Value, out var minor)
               && uint.TryParse(m.Groups[3].Value, out var patch)
            ? (int)((major + 7ul * minor + 3ul * patch) % Kinds)
            : (int)(SplashRandom.Hash(version) % Kinds);
    }

    /// <summary>The layout of <paramref name="version"/>: the first draw of its stream.</summary>
    internal static SplashLayout LayoutOf(string version) => PickLayout(new SplashRandom(version));

    private static SplashLayout PickLayout(SplashRandom r) => r.Pick(SplashLayout.TextLeft, SplashLayout.TextBottom,
        SplashLayout.TextRight, SplashLayout.TextBottom, SplashLayout.TextLeft);

    /// <summary>Where the art and the text go in one layout.</summary>
    internal readonly record struct Frame(SplashLayout Layout, SRect Art, SRect Text)
    {
        public bool Wide => Layout == SplashLayout.TextBottom;

        public static Frame Of(SplashLayout layout) => layout switch
        {
            SplashLayout.TextLeft => new(layout, new SRect(158, 0, 262, 300), new SRect(0, 0, 150, 300)),
            SplashLayout.TextRight => new(layout, new SRect(0, 0, 262, 300), new SRect(270, 0, 150, 300)),
            _ => new(layout, new SRect(0, 0, 420, 200), new SRect(0, 204, 420, 96)),
        };
    }

    /// <summary>Lines stepping between two shapes. <c>shape(u, t)</c> is the point at u (0–1)
    /// along the line that is t (0–1) of the way through the bundle.</summary>
    internal sealed class Bundle(int from, int to)
    {
        public readonly List<SplashLine> Lines = new();

        public void Add(int count, int samples, Func<double, double, SPoint> shape, Func<double, double>? mix = null) =>
            Add(count, samples, from, to, shape, mix);

        public void Add(int count, int samples, int a, int b, Func<double, double, SPoint> shape, Func<double, double>? mix = null)
        {
            for (int i = 0; i < count; i++)
            {
                double t = count > 1 ? (double)i / (count - 1) : 0;
                var points = new SPoint[samples + 1];
                for (int j = 0; j <= samples; j++) points[j] = shape((double)j / samples, t);
                Lines.Add(new SplashLine(new EqList<SPoint>(points), new SplashInk(a, b, mix?.Invoke(t) ?? t)));
            }
        }
    }

    private static void Draw(SplashKind kind, Bundle o, SplashRandom r, bool wide)
    {
        switch (kind)
        {
            case SplashKind.Ribbon: Ribbon(o, r, wide); break;
            case SplashKind.String: PluckedString(o, r, wide); break;
            case SplashKind.Orbit: Orbit(o, r); break;
            case SplashKind.Filter: Filter(o, r); break;
            case SplashKind.Weave: Weave(o, r, wide); break;
            case SplashKind.Ripple: Ripple(o, r); break;
            case SplashKind.Envelope: Envelope(o, r); break;
            default: Phase(o, r); break;
        }
    }

    // ---- kinds of line ---------------------------------------------------------------

    /// <summary>The About wave: a band whose half-width crosses zero at its knots.</summary>
    private static void Ribbon(Bundle o, SplashRandom r, bool wide)
    {
        int knots = wide ? r.Pick(2, 3, 3) : 2;
        double width = r.Range(0.7, 1), swing = r.Range(0.35, 0.75) * r.Sign(), f = r.Range(0.8, 1.3);
        double ph = wide ? r.Range(0, Tau) : 0, lean = r.Range(0.05, 0.11) * r.Sign(), off = wide ? r.Range(0.15, 0.45) : 0;
        o.Add(r.Pick(28, 31, 34), 130, (u, t) =>
        {
            double s = 2 * t - 1, q = knots * u + off, grow = wide ? 1 : Math.Pow(u, 0.8);
            return new SPoint(u + lean * s * Math.Sin(Math.PI * u) * Math.Cos(Math.PI * q),
                s * width * Math.Sin(Math.PI * q) * (wide ? 0.8 : 0.35 + 0.65 * u) + swing * grow * Math.Sin(Tau * f * u + ph));
        });
    }

    /// <summary>Snapshots of a plucked string, two modes through half a period.</summary>
    private static void PluckedString(Bundle o, SplashRandom r, bool wide)
    {
        int n = wide ? r.Pick(2, 3, 4) : r.Pick(1, 2, 3), m = n + r.Pick(1, 2);
        double b = r.Range(0.3, 0.65) * r.Sign();
        o.Add(r.Pick(30, 36, 40), 140, (u, t) => new SPoint(u,
            Math.Cos(Math.PI * t) * Math.Sin(n * Math.PI * u) + b * Math.Cos(Math.PI * t * m / n) * Math.Sin(m * Math.PI * u)));
    }

    /// <summary>A lobed loop turning as it shrinks.</summary>
    private static void Orbit(Bundle o, SplashRandom r)
    {
        int n = r.Pick(2, 2, 3, 5);
        double k = n == 2 ? r.Range(0.3, 0.42) : r.Range(0.14, 0.24), turn = r.Range(0.45, 0.8) * Tau / n * r.Sign(), inner = r.Range(0.28, 0.45);
        o.Add(r.Pick(26, 30, 34), 170, (u, t) =>
            Polar((1 - (1 - inner) * t) * (1 + k * Math.Cos(n * u * Tau)), u * Tau + turn * t));
    }

    /// <summary>A resonant low-pass response, cutoff and resonance sweeping up.</summary>
    private static void Filter(Bundle o, SplashRandom r)
    {
        double q0 = r.Range(1.1, 1.8), q1 = r.Range(3, 5), c0 = r.Range(0.16, 0.26), c1 = r.Range(0.68, 0.8);
        o.Add(r.Pick(28, 32, 36), 190, (u, t) =>
        {
            double x = Math.Pow(2, (u - (c0 + (c1 - c0) * t)) * 7), q = q0 + (q1 - q0) * t, a = 1 - x * x, b = x / q;
            return new SPoint(u, -1 / Math.Sqrt(a * a + b * b) - (t - 0.5) * 0.35 * (1 - u));
        });
    }

    /// <summary>Two bands crossing, each near one end of the colour pair.</summary>
    private static void Weave(Bundle o, SplashRandom r, bool wide)
    {
        double f = wide ? r.Range(0.9, 1.4) : r.Range(0.7, 1), ph = r.Range(0, Tau), w = r.Range(0.42, 0.62);
        int n = r.Pick(15, 18, 20);
        foreach (int d in new[] { 1, -1 })
            o.Add(n, 130, (u, t) =>
            {
                double s = 2 * t - 1, th = Tau * f * u + ph, grow = wide ? 1 : Math.Pow(u, 0.7);
                return new SPoint(u, grow * (d * Math.Sin(th) * 0.9 + s * w * (0.55 + 0.45 * Math.Cos(th + d))));
            }, t => d > 0 ? t * 0.3 : 1 - t * 0.3);
    }

    /// <summary>Rings spreading from a point, waved and twisted more the further they get.</summary>
    private static void Ripple(Bundle o, SplashRandom r)
    {
        int n = r.Pick(3, 4, 5, 6);
        double k = r.Range(0.12, 0.24), twist = r.Range(0.8, 2.4) * r.Sign(), ph = r.Range(0, Tau), dx = r.Range(-0.3, 0.3), dy = r.Range(-0.25, 0.25);
        o.Add(r.Pick(20, 24, 28), 170, (u, t) =>
        {
            double s = 0.05 + 0.95 * t;
            var p = Polar(s * (1 + k * s * Math.Sin(n * u * Tau + ph + twist * s)), u * Tau);
            return new SPoint(p.X + dx * (1 - s), p.Y + dy * (1 - s));
        });
    }

    /// <summary>An ADSR envelope, attack and sustain opening step by step.</summary>
    private static void Envelope(Bundle o, SplashRandom r)
    {
        double a0 = r.Range(0.05, 0.1), a1 = r.Range(0.32, 0.44), s0 = r.Range(0.12, 0.25), s1 = r.Range(0.6, 0.78), release = r.Range(0.68, 0.76);
        o.Add(r.Pick(28, 32, 36), 200, (u, t) =>
        {
            double attack = a0 + (a1 - a0) * t, sustain = s0 + (s1 - s0) * t, decay = 0.05 + 0.05 * t;
            double Held(double x) => sustain + (1 - sustain) * Math.Exp(-(x - attack) / decay);
            double y = u < attack ? (1 - Math.Exp(-3 * u / attack)) / (1 - Math.Exp(-3))
                : u < release ? Held(u)
                : Held(release) * (Math.Exp(-4 * (u - release) / (1 - release)) - Math.Exp(-4)) / (1 - Math.Exp(-4));
            return new SPoint(u, -y);
        });
    }

    /// <summary>A Lissajous figure drifting out of phase.</summary>
    private static void Phase(Bundle o, SplashRandom r)
    {
        var (a, b) = r.Pick((1, 2), (2, 3), (3, 2), (3, 4), (1, 3));
        double d = r.Range(0, 1.5), span = r.Range(0.45, 0.8);
        o.Add(r.Pick(20, 24, 28), 260, (u, t) => new SPoint(Math.Sin(a * u * Tau + d + span * t), Math.Sin(b * u * Tau)));
    }

    // ---- placing -----------------------------------------------------------------------

    internal static SPoint Polar(double radius, double angle) => new(radius * Math.Cos(angle), radius * Math.Sin(angle));

    /// <summary>Scales the bundle into the art area. Loops keep their proportions and sit inside
    /// it; open lines run off the card's own edge, never into the text.</summary>
    private static IEnumerable<SplashLine> Fit(List<SplashLine> lines, SplashKind kind, Frame frame)
    {
        bool closed = kind is SplashKind.Orbit or SplashKind.Ripple or SplashKind.Phase;
        bool pinned = kind is SplashKind.String or SplashKind.Filter or SplashKind.Envelope;
        var all = lines.SelectMany(l => l.Points).ToArray();
        double x0 = all.Min(p => p.X), x1 = all.Max(p => p.X), y0 = all.Min(p => p.Y), y1 = all.Max(p => p.Y);

        double inset = closed ? 16 : pinned && frame.Wide ? 24 : 0, padY = frame.Wide ? 20 : closed ? 24 : 64;
        double left = frame.Art.X + inset, w = frame.Art.W - 2 * inset, h = frame.Art.H - 2 * padY;
        double sx = w / (closed ? x1 - x0 : 1), sy = h / (y1 - y0), ox = left, oy = padY;
        if (kind == SplashKind.Phase) sx = Math.Min(sx, frame.Wide ? 150 : 200);
        else if (closed) sx = sy = Math.Min(sx, sy);
        if (closed)
        {
            ox += (w - sx * (x1 - x0)) / 2;
            oy += (h - sy * (y1 - y0)) / 2;
        }
        bool mirror = !closed && frame.Layout == SplashLayout.TextRight;
        SPoint Place(SPoint p)
        {
            double x = closed ? p.X - x0 : mirror ? 1 - p.X : p.X;
            return new SPoint(ox + x * sx, oy + (p.Y - y0) * sy);
        }
        return lines.Select(l => l with { Points = new EqList<SPoint>(l.Points.Select(Place)) });
    }
}
