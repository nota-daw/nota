// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.App;

internal readonly record struct DspPoint(double Time, double? Load, int Dropouts);

internal sealed class DspHistory
{
    private readonly List<DspPoint> _live = new();
    private DspPoint[]? _frozen;
    private int? _lastCount;

    public bool Paused => _frozen != null;
    public void TogglePause() => _frozen = Paused ? null : _live.ToArray();

    public void Add(double time, double? load, int xrunCount)
    {
        int delta = _lastCount is int last ? Math.Max(0, xrunCount - last) : 0;
        _lastCount = xrunCount;
        _live.Add(new(time, load, delta));
        _live.RemoveAll(p => p.Time <= time - 60);
    }

    public DspPoint[] Visible(int seconds)
    {
        IReadOnlyList<DspPoint> source = _frozen ?? (IReadOnlyList<DspPoint>)_live;
        if (source.Count == 0) return [];
        double start = source[^1].Time - seconds;
        return source.Where(p => p.Time > start).ToArray();
    }

    public void Reset(int current)
    {
        _live.Clear();
        _lastCount = current;
        if (Paused) _frozen = [];
    }

    public static double?[] ThreadRates(double elapsed, double[] previous, double[] now)
    {
        var rates = new double?[now.Length];
        if (previous.Length != now.Length || elapsed <= 0) return rates;
        for (int i = 0; i < now.Length; ++i)
        {
            double delta = now[i] - previous[i];
            if (double.IsFinite(delta) && delta >= 0) rates[i] = Math.Min(100, delta * 100 / elapsed);
        }
        return rates;
    }
}
