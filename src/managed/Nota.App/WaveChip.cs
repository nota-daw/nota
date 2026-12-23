// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The small value chips over the audio clip editor's wave: a segment's tempo, the selected warp
// marker's position, the ADSR stage under the hand.

using Avalonia;
using Avalonia.Media;
using Nota.Application;

namespace Nota.App;

internal static class WaveChip
{
    public const double Height = 16;
    private static readonly IPen Edge = new Pen(NotaPalette.BorderDefault, 1);
    private static readonly IPen EdgeHot = new Pen(NotaPalette.BorderBrass, 1);

    public static NotaFormattedText Text(string text, bool hot = true)
        => new NotaFormattedText(text, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Measure, 9, hot ? NotaPalette.AccentBright : NotaPalette.TextSecondary);

    public static double Width(NotaFormattedText text) => text.Width + 12;

    public static Rect Draw(DrawingContext ctx, NotaFormattedText text, double x, double y, bool hot = true)
    {
        var chip = new Rect(x, y, Width(text), Height);
        ctx.DrawRectangle(hot ? NotaPalette.AccentSubtle : NotaPalette.Panel, hot ? EdgeHot : Edge, chip.Deflate(0.5), NotaRadius.SwitchValue, NotaRadius.SwitchValue);
        ctx.DrawText(text, new Point(chip.X + 6, chip.Y + (Height - text.Height) / 2));
        return chip;
    }
}
