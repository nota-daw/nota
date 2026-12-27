// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application;

namespace Nota.App;

/// <summary>The decibel marks beside a <see cref="VFader"/> of the same height, each level with the middle
/// of the cap at that volume (specs/152).</summary>
internal sealed class FaderMarks : Control
{
    // In order of need: on a short fader a mark that would touch an earlier one is left out.
    private static readonly (double Gain, string Text)[] Marks =
        [(1, "0"), (AudioMath.DbToLin(-12), "−12"), (AudioMath.DbToLin(-48), "−48"), (FaderScale.Max, "+3.5")];

    public FaderMarks() { Width = 16; IsHitTestVisible = false; }

    /// <summary>The marks that fit a fader <paramref name="height"/> high, and where the middle of each stands.</summary>
    internal static IEnumerable<(string Text, double Y)> Places(double height, double line)
    {
        var taken = new List<double>();
        foreach (var (gain, text) in Marks)
        {
            double y = VFader.CapMiddle(gain, height);
            if (taken.Exists(t => Math.Abs(t - y) < line)) continue;
            taken.Add(y);
            yield return (text, y);
        }
    }

    public override void Render(DrawingContext ctx)
    {
        static NotaFormattedText Text(string s) => new NotaFormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, NotaFonts.Measure, 7, NotaPalette.TextDisabled);
        foreach (var (text, y) in Places(Bounds.Height, Text("0").Height))
        {
            var t = Text(text);
            ctx.DrawText(t, new Point(Bounds.Width - t.Width, y - t.Height / 2));
        }
    }
}
