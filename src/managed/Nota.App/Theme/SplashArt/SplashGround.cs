// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The gradient behind the splash's lines (specs/150): one or two of the picture's colours
// fading into the panel, all but gone by the text. It has a random stream of its own, so the
// lines of a version do not depend on it. Pure and Avalonia-free — the smoke test links it.

namespace Nota.App;

internal enum SplashWash { Halo, Slope, Horizon, Corners }

internal static class SplashGround
{
    /// <summary>The fades for <paramref name="version"/>, which picks the shape unless
    /// <paramref name="shape"/> names one.</summary>
    public static EqList<SplashFade> Compose(string version, SplashArtComposer.Frame frame, int a, int b, SplashWash? shape)
    {
        var r = new SplashRandom("wash " + version);
        return new EqList<SplashFade>((shape ?? (SplashWash)(int)(r.Next() * 4)) switch
        {
            SplashWash.Halo => Halo(r, frame, a, b),
            SplashWash.Slope => Slope(r, frame, a, b),
            SplashWash.Horizon => Horizon(r, frame, a, b),
            _ => Corners(r, frame, a, b),
        });
    }

    // The card edge away from the text, and the edge of the text's area.
    private static double Far(SplashArtComposer.Frame f) => f.Layout == SplashLayout.TextLeft ? SplashScene.Width : 0;
    private static double Near(SplashArtComposer.Frame f) => f.Layout == SplashLayout.TextLeft ? 150 : 270;

    private static SplashFade[] Halo(SplashRandom r, SplashArtComposer.Frame f, int a, int b)
    {
        double cx = f.Art.X + f.Art.W / 2, cy = f.Wide ? 96 : 150, d = r.Range(40, 80) * r.Sign();
        return new[]
        {
            Radial(cx - d, cy - r.Range(10, 40), r.Range(170, 210), b, 1),
            Radial(cx + d, cy + r.Range(10, 40), r.Range(150, 190), a, 0.9),
        };
    }

    private static SplashFade[] Slope(SplashRandom r, SplashArtComposer.Frame f, int a, int b) => f.Wide
        ? new[] { Linear(r.Flip() ? 0 : 420, 0, 210, 215, a, 1), Linear(210, -40, 210, 200, b, 0.6) }
        : new[] { Linear(Far(f), 0, Near(f), 190, a, 1), Linear(Far(f), 300, Near(f), 170, b, 0.8) };

    private static SplashFade[] Horizon(SplashRandom r, SplashArtComposer.Frame f, int a, int b) => f.Wide
        ? new[] { Linear(210, 0, 210, 205, a, 1), Radial(r.Range(60, 360), 0, r.Range(180, 240), b, 0.8) }
        : new[] { Linear(Far(f), 150, Near(f), 150, a, 0.9), Radial(Far(f), r.Range(20, 280), r.Range(190, 240), b, 0.9) };

    private static SplashFade[] Corners(SplashRandom r, SplashArtComposer.Frame f, int a, int b)
    {
        bool up = r.Flip();
        return f.Wide
            ? new[] { Radial(0, up ? 0 : 120, 230, a, 1), Radial(420, up ? 120 : 0, 230, b, 1) }
            : new[] { Radial(Far(f), 0, 230, up ? a : b, 1), Radial(Far(f), 300, 230, up ? b : a, 1) };
    }

    private static SplashFade Radial(double x, double y, double radius, int track, double strength) =>
        new(track, strength, new SPoint(x, y), new SPoint(x, y), radius);

    private static SplashFade Linear(double x1, double y1, double x2, double y2, int track, double strength) =>
        new(track, strength, new SPoint(x1, y1), new SPoint(x2, y2), 0);
}
