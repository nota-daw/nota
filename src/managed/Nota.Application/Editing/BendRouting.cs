// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The routing descriptor a note's Bend curve needs to reach a hosted instrument (#1343).
// Built-in synths take the semitone bend straight from the engine; a VST3/AU receives ordinary
// MIDI, so a note with a Bend curve and no descriptor plays as standard MIDI: pitch wheel on
// channel 1 at the default sensitivity of 2 semitones per side (channel-wide, as MIDI defines
// pitch bend). A note that already carries a route (LILT's MPE, channel or CC choice) keeps it.

using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

public static class BendRouting
{
    /// <summary>MIDI's default pitch bend route: channel 1, pitch wheel, 2 semitones per side.</summary>
    public static float StandardMidi => NoteBendRoute.Encode(1, 2, -1);

    /// <summary>Adds <paramref name="curve"/>'s points for <paramref name="dimension"/> to
    /// <paramref name="points"/>, giving a Bend curve the standard route when it has none.</summary>
    public static void AddCurve(List<ExpressionPoint> points, ExpressionDimension dimension,
        IReadOnlyList<(float Beat, float Value)>? curve)
    {
        if (curve is null) return;
        foreach (var (beat, value) in curve) points.Add(new ExpressionPoint((int)dimension, beat, value));
        if (dimension == ExpressionDimension.Bend) EnsureRoute(points);
    }

    /// <summary>Adds <see cref="StandardMidi"/> to <paramref name="points"/> when they hold a
    /// Bend curve and no routing descriptor; a stored route is left untouched.</summary>
    public static void EnsureRoute(List<ExpressionPoint> points)
    {
        bool bend = false, route = false;
        foreach (var p in points)
        {
            if (p.Dimension == (int)ExpressionDimension.Bend) bend = true;
            if (p.Dimension == (int)ExpressionDimension.BendRoute) route = true;
        }
        if (bend && !route) points.Add(new ExpressionPoint((int)ExpressionDimension.BendRoute, 0, StandardMidi));
    }

    /// <summary>Ensures the route, then returns the points ordered by dimension (the store's shape).</summary>
    public static ExpressionPoint[] SortedWithRoute(List<ExpressionPoint> points)
    {
        EnsureRoute(points);
        return points.OrderBy(p => p.Dimension).ToArray();
    }
}
