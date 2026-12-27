// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Nota.Presentation.Devices;

namespace Nota.App;

/// <summary>The spectrum of a detector's key, and the plot it is drawn in: what the key graphs of the compressor and
/// of Transient share.</summary>
internal sealed class KeySpectrum
{
    private const int FftN = 2048, Bins = FftN / 2;
    private const double FMin = 20, FMax = 20000, Kept = 1;   // seconds
    private static readonly LogAxis Axis = new(FMin, FMax);
    private readonly double[] _re = new double[FftN], _im = new double[FftN], _hann = new double[FftN], _db = new double[Bins];
    private double _sr = 48000, _heardAt;

    public KeySpectrum()
    {
        for (int i = 0; i < FftN; i++) _hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftN - 1));
        Array.Fill(_db, -120);
    }

    public bool Has { get; private set; }
    public double PeakHz { get; private set; }

    public static double XOf(double hz, double w) => Axis.Within(hz) * w;
    public static double HzOf(double x, double w) => Axis.Hz(x / Math.Max(1, w));

    /// <summary>Analyse the key samples (oldest→newest, at least 2048), <paramref name="now"/> in seconds. A silent
    /// frame keeps the last frame that had signal for about a second, so a drum key does not blink out between hits.
    /// True when there is something else to draw.</summary>
    public bool Hear(float[] src, int offset, int count, double sampleRate, double now)
    {
        bool had = Has;
        if (count < FftN) { Has = false; return had; }
        _sr = sampleRate > 0 ? sampleRate : 48000;
        int s0 = offset + count - FftN;
        double energy = 0;
        for (int i = 0; i < FftN; i++) { double v = src[s0 + i]; energy += v * v; _re[i] = v * _hann[i]; _im[i] = 0; }
        if (energy <= 1e-10)
        {
            if (!had || now - _heardAt <= Kept) return false;
            (Has, PeakHz) = (false, 0);
            return true;
        }
        (_heardAt, Has) = (now, true);
        CompKeyView.Fft(_re, _im);
        double refMag = FftN / 4.0, best = -200;
        int bestK = 0;
        for (int k = 1; k < Bins; k++)
        {
            _db[k] = 20 * Math.Log10(Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) / refMag + 1e-9);
            if (k * _sr / FftN >= FMin && _db[k] > best) (best, bestK) = (_db[k], k);
        }
        PeakHz = bestK * _sr / FftN;
        return true;
    }

    /// <summary>The plot's window and grid, and the spectrum when there is one. Returns where a level is.</summary>
    public Func<double, double> Draw(DrawingContext ctx, Rect rect, bool listen)
    {
        const double floor = -84, ceil = 0;
        double w = rect.Width, top = NotaGraph.PlotTop, bot = rect.Height - NotaGraph.PlotFloor;
        double Y(double db) => top + Math.Clamp((ceil - db) / (ceil - floor), 0, 1) * (bot - top);
        NotaGraph.Window(ctx, rect);
        if (listen) ctx.DrawRectangle(null, new Pen(NotaPalette.BorderBrass, 1), new RoundedRect(rect.Deflate(0.5), NotaGraph.Radius));
        foreach (double f in new[] { 100.0, 1000, 10000 }) { double gx = XOf(f, w); ctx.DrawLine(NotaGraph.GridPen, new Point(gx, top), new Point(gx, bot)); }
        for (int i = 1; i <= 3; i++) { double gy = top + (bot - top) * i / 4.0; ctx.DrawLine(NotaGraph.GridPen, new Point(2, gy), new Point(w - 2, gy)); }
        if (!Has) return Y;

        var pts = new List<Point>();
        int cols = Math.Max(8, (int)(w / 2));
        for (int c = 0; c <= cols; c++)
        {
            double f0 = HzOf((c - 0.5) * w / cols, w), f1 = HzOf((c + 0.5) * w / cols, w);
            int k0 = Math.Max(1, (int)(f0 * FftN / _sr)), k1 = Math.Min(Bins - 1, Math.Max(k0, (int)(f1 * FftN / _sr)));
            double db = -120;
            for (int k = k0; k <= k1; k++) db = Math.Max(db, _db[k]);
            pts.Add(new Point(c * w / cols, Y(db)));
        }
        CompDraw.Polyline(ctx, NotaGraph.PrimaryPen, pts);
        return Y;
    }
}
