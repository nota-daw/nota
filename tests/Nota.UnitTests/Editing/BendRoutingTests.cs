// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class BendRoutingTests
{
    private static ExpressionPoint Bend(float beat, float value) => new((int)ExpressionDimension.Bend, beat, value);
    private static ExpressionPoint Route(float value) => new((int)ExpressionDimension.BendRoute, 0, value);

    [Fact]
    public void StandardMidiIsTheDefaultPitchBendRoute()
    {
        Assert.Equal((1, 2, -1), NoteBendRoute.Decode(BendRouting.StandardMidi));
    }

    [Fact]
    public void ABendWithoutARouteGetsTheStandardMidiRoute()
    {
        var points = new List<ExpressionPoint>
        {
            Bend(0, 0), Bend(1, -1), new((int)ExpressionDimension.Pressure, 0, 0.5f),
        };

        BendRouting.EnsureRoute(points);

        var route = points.Where(p => p.Dimension == (int)ExpressionDimension.BendRoute).ToList();
        Assert.Single(route);
        Assert.Equal(0f, route[0].Beat);
        Assert.Equal(BendRouting.StandardMidi, route[0].Value);
    }

    [Fact]
    public void AnExistingRouteIsKept()
    {
        var mpe = NoteBendRoute.Encode(0, 48);
        var points = new List<ExpressionPoint> { Bend(0, 0), Bend(1, 1), Route(mpe) };

        BendRouting.EnsureRoute(points);
        BendRouting.EnsureRoute(points);

        var route = points.Where(p => p.Dimension == (int)ExpressionDimension.BendRoute).ToList();
        Assert.Single(route);
        Assert.Equal(mpe, route[0].Value);
    }

    [Fact]
    public void NoBendAddsNoRoute()
    {
        var points = new List<ExpressionPoint> { new((int)ExpressionDimension.Pressure, 0, 0.5f) };

        BendRouting.EnsureRoute(points);

        Assert.DoesNotContain(points, p => p.Dimension == (int)ExpressionDimension.BendRoute);
    }

    [Fact]
    public void AddCurveGivesANewBendTheStandardRoute()
    {
        var points = new List<ExpressionPoint> { new((int)ExpressionDimension.Pressure, 0, 0.5f) };

        BendRouting.AddCurve(points, ExpressionDimension.Bend, new List<(float Beat, float Value)> { (0, 0), (1, 1) });

        Assert.Equal(2, points.Count(p => p.Dimension == (int)ExpressionDimension.Bend));
        var route = points.Where(p => p.Dimension == (int)ExpressionDimension.BendRoute).ToList();
        Assert.Single(route);
        Assert.Equal(BendRouting.StandardMidi, route[0].Value);
    }

    [Fact]
    public void SortedWithRouteOrdersByDimension()
    {
        var points = new List<ExpressionPoint> { Bend(0, 1), new((int)ExpressionDimension.Pressure, 0, 0.5f) };

        var result = BendRouting.SortedWithRoute(points);

        Assert.Equal(result.OrderBy(p => p.Dimension), result);
        Assert.Contains(result, p => p.Dimension == (int)ExpressionDimension.BendRoute);
    }
}
