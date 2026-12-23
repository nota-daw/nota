// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The splash's holiday pictures, 15 December to 10 January (specs/150): a fir, baubles, a
// snowflake or a garland, drawn with the same bundles of thin lines as the rest of the year.
// The version picks which one, its details and the layout. Drawn straight in card
// coordinates. Pure and Avalonia-free — the smoke test links it.

using System;

namespace Nota.App;

internal static class SplashHolidayComposer
{
    private const double Tau = Math.PI * 2;
    // Track-colour indices, named for what they stand for here.
    private const int Green = 0, Teal = 1, Blue = 3, Gold = 4, Violet = 5, Rose = 6, Thread = 8;

    public static SplashScene Compose(string version)
    {
        var kind = KindOf(version);
        var frame = SplashArtComposer.Frame.Of(SplashArtComposer.LayoutOf(version));
        var art = new Canvas(new SplashRandom("festive " + version), frame);
        var (a, b, wash) = kind switch
        {
            SplashKind.Fir => (Blue, Teal, SplashWash.Horizon),
            SplashKind.Baubles => (Violet, Rose, SplashWash.Halo),
            SplashKind.Snowflake => (Blue, Violet, SplashWash.Corners),
            _ => (Violet, Blue, SplashWash.Horizon),
        };
        switch (kind)
        {
            case SplashKind.Fir: art.Firs(); break;
            case SplashKind.Baubles: art.Baubles(); break;
            case SplashKind.Snowflake: art.Snowflakes(); break;
            default: art.Garland(); break;
        }
        return new SplashScene(version, frame.Layout, frame.Art, frame.Text, kind,
            SplashGround.Compose(version, frame, a, b, wash), new EqList<SplashLine>(art.Lines));
    }

    /// <summary>The offset gives 0.64.1, the first release with holiday art, the baubles.</summary>
    internal static SplashKind KindOf(string version) => SplashKind.Fir + (SplashArtComposer.KindIndex(version) + 2) % 4;

    private sealed class Canvas(SplashRandom r, SplashArtComposer.Frame frame)
    {
        private readonly SplashArtComposer.Bundle _o = new(Green, Teal);
        private readonly double _cx = frame.Art.X + frame.Art.W / 2;

        public System.Collections.Generic.List<SplashLine> Lines => _o.Lines;

        // ---- fir ---------------------------------------------------------------------

        public void Firs()
        {
            int tiers = r.Pick(3, 4);
            if (!frame.Wide) { Fir(_cx + 4, 52, 216, 96, 46, tiers, Green, Teal); return; }
            double d = r.Range(92, 112);
            Fir(_cx - d, 72, 116, 44, 26, 3, Teal, Blue);
            Fir(_cx + d, 58, 130, 50, 28, 3, Teal, Blue);
            Fir(_cx, 30, 160, 74, 40, tiers, Green, Teal);
        }

        /// <summary>Drooping branches, their span growing in tiers, under a star.</summary>
        private void Fir(double x, double top, double height, double halfWidth, int lines, int tiers, int a, int b)
        {
            _o.Add(lines, 60, a, b, (u, t) =>
            {
                double tier = Math.Min(tiers - 1, Math.Floor(t * tiers)), f = t * tiers - tier, e = 2 * u - 1;
                double span = halfWidth * ((tier + f) / tiers * 0.55 + 0.45 * f * (tier + 1) / tiers + 0.03);
                return new SPoint(x + e * span, top + height * t * 0.88 + Math.Pow(Math.Abs(e), 1.7) * span * 0.32);
            });
            _o.Add(5, 100, Gold, Gold, (u, t) =>
            {
                double angle = u * Tau - Math.PI / 2;
                double radius = 9 * (0.25 + 0.75 * t) * (1 - 0.55 * (1 - Math.Pow(Math.Abs(Math.Cos(2.5 * (angle + Math.PI / 2))), 1.6)));
                return At(x, top - 9, SplashArtComposer.Polar(radius, angle));
            });
        }

        // ---- baubles -------------------------------------------------------------------

        private static readonly (int A, int B)[] Glass = { (Rose, Gold), (Blue, Teal), (Green, Teal), (Violet, Rose) };

        public void Baubles()
        {
            int first = (int)(r.Next() * Glass.Length);
            (int, int) Pair(int i) => Glass[(first + i) % Glass.Length];
            if (frame.Wide)
            {
                Ball(_cx - 128, r.Range(82, 104), 34, Pair(1), 17);
                Ball(_cx + r.Range(-8, 8), 122, 60, Pair(0), 28);
                Ball(_cx + 126, r.Range(70, 96), 42, Pair(2), 20);
            }
            else
            {
                Ball(_cx + 36, 178, 76, Pair(0), 32);
                Ball(_cx - 68, r.Range(78, 92), 38, Pair(1), 18);
            }
        }

        /// <summary>A glass ball by its meridians, tilted, on a thread from the top edge.</summary>
        private void Ball(double x, double y, double radius, (int A, int B) pair, int lines)
        {
            double twist = r.Range(0.12, 0.3) * r.Sign(), tilt = r.Range(-0.35, 0.35);
            _o.Add(1, 1, Thread, Thread, (u, _) => new SPoint(x, u * (y - radius - 5)));
            _o.Add(3, 1, Gold, Gold, (u, t) => new SPoint(x + (2 * u - 1) * radius * 0.13, y - radius - 1 - t * 4));
            _o.Add(lines, 110, pair.A, pair.B, (u, t) =>
            {
                // The twist is gone on the outermost meridians, so the outline stays a circle.
                double q = u * Tau, m = 2 * t - 1, py = Math.Sin(q), e = Math.Cos(q) * (m + twist * 1.6 * py * (1 - m * m));
                return new SPoint(x + radius * (e * Math.Cos(tilt) - py * Math.Sin(tilt)), y + radius * (e * Math.Sin(tilt) + py * Math.Cos(tilt)));
            });
        }

        // ---- snowflake -----------------------------------------------------------------

        public void Snowflakes()
        {
            const double upright = Math.PI / 6;
            double barb = r.Range(0.25, 0.5);
            if (frame.Wide)
            {
                Flake(_cx, 100, 88, 30, Blue, Teal, upright, barb);
                Flake(_cx - 142, r.Range(62, 84), 36, 14, Blue, Thread, upright + r.Range(0, 0.5), barb);
                Flake(_cx + 140, r.Range(112, 138), 44, 16, Violet, Blue, upright + r.Range(0, 0.5), barb);
            }
            else
            {
                Flake(_cx + 6, 176, 104, 34, Blue, Teal, upright, barb);
                Flake(_cx - 64, 50, 32, 13, Violet, Blue, upright + r.Range(0, 0.5), barb);
            }
        }

        /// <summary>Straight-sided rings from a hexagon to a six-pointed star, with barbs on every arm.</summary>
        private void Flake(double x, double y, double size, int lines, int a, int b, double turn, double barb)
        {
            SPoint Out(double radius, double angle) => At(x, y, SplashArtComposer.Polar(size * radius, angle + turn));
            _o.Add(lines, 120, a, b, (u, t) =>
            {
                double Radius(int i) => i % 2 != 0 ? (0.05 + 0.95 * t) * (0.866 - 0.62 * t) : 0.05 + 0.95 * t;
                double at = u * 12, f = at - Math.Floor(at);
                int side = (int)Math.Floor(at) % 12;
                SPoint p = Out(Radius(side), side * Tau / 12), q = Out(Radius(side + 1), (side + 1) * Tau / 12);
                return new SPoint(p.X + (q.X - p.X) * f, p.Y + (q.Y - p.Y) * f);
            });
            for (int arm = 0; arm < 6; arm++)
                foreach (int side in new[] { 1, -1 })
                {
                    double along = arm * Tau / 6;
                    _o.Add(6, 1, a, b, (u, t) =>
                    {
                        double length = (0.3 - 0.17 * t) * (0.8 + barb * 0.6) * u;
                        double px = 0.5 + 0.3 * t + length * Math.Cos(Tau / 6), py = length * Math.Sin(Tau / 6) * side;
                        return Out(Math.Sqrt(px * px + py * py), along + Math.Atan2(py, px));
                    });
                }
        }

        // ---- garland -------------------------------------------------------------------

        private static readonly int[] Lamps = { Rose, Gold, Teal, Blue };

        public void Garland()
        {
            if (frame.Wide)
            {
                double a = 150 + r.Range(-8, 8), b = 282 + r.Range(-8, 8);
                Swag(new SPoint(0, 16), new SPoint(a, 26), 78, 20, Green, Teal, 3);
                Swag(new SPoint(a, 26), new SPoint(b, 20), 112, 24, Teal, Blue, 4);
                Swag(new SPoint(b, 20), new SPoint(420, 12), 72, 20, Blue, Teal, 3);
                return;
            }
            // The wires stop short of the text's side.
            double middle = frame.Art.X + frame.Art.W * r.Range(0.42, 0.55);
            double left = frame.Art.X + (frame.Layout == SplashLayout.TextLeft ? 8 : 0);
            double right = frame.Art.X + frame.Art.W - (frame.Layout == SplashLayout.TextRight ? 8 : 0);
            Swag(new SPoint(left, 26), new SPoint(middle, 40), 80, 18, Green, Teal, 3);
            Swag(new SPoint(middle, 40), new SPoint(right, 20), 96, 20, Teal, Blue, 3);
            Swag(new SPoint(left, 120), new SPoint(right, 96), 128, 26, Blue, Teal, 6);
        }

        /// <summary>Wires between two pegs, sagging further line by line, lamps on the lowest.</summary>
        private void Swag(SPoint from, SPoint to, double sag, int lines, int a, int b, int lamps)
        {
            SPoint Wire(double u, double g) => new(from.X + (to.X - from.X) * u, from.Y + (to.Y - from.Y) * u + g * 4 * u * (1 - u));
            _o.Add(lines, 60, a, b, (u, t) => Wire(u, sag * (0.12 + 0.88 * t)));
            for (int i = 1; i <= lamps; i++)
            {
                var peg = Wire((double)i / (lamps + 1), sag);
                int colour = Lamps[(i + lines) % Lamps.Length];
                _o.Add(5, 40, colour, colour, (u, t) =>
                {
                    double q = u * Tau, k = 0.2 + 0.8 * t;
                    return new SPoint(peg.X + 5.2 * k * Math.Sin(q) * (1 - 0.35 * Math.Cos(q)), peg.Y + 9 - 8 * k * Math.Cos(q));
                });
            }
        }

        private static SPoint At(double x, double y, SPoint p) => new(x + p.X, y + p.Y);
    }
}
