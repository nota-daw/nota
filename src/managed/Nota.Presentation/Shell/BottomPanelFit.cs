// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>One panel under the main view: the height it was asked for, its minimum and the
/// splitter above it. A hidden panel is <c>default</c>.</summary>
public readonly record struct BottomPanel(bool Shown, double Wanted, double Min, double Splitter = 0)
{
    internal double Asked => Shown ? Math.Max(Wanted, Min) : 0;
    internal double Least => Shown ? Min + Splitter : 0;
}

/// <summary>The heights of the panels under the main view (specs/151 R10). When the window is too
/// short for all of them the main view keeps its minimum and the Mixer gives way first (its strips
/// fit any height down to their core), then the controller, then the Detail panel (device cards
/// have a fixed height, so it clips), each down to its minimum. What was asked for never changes,
/// so a panel grows back with the window.</summary>
/// <param name="Mixer">Its height; 0 when hidden or folded.</param>
/// <param name="Controller">Its height; 0 when hidden.</param>
/// <param name="Detail">Its height; 0 when hidden.</param>
/// <param name="MixerFolded">The Mixer is shown but the screen has no room for it. This is not hiding it.</param>
/// <param name="MinBody">The least height that holds the main view and every panel left.</param>
public readonly record struct BottomPanelFit(double Mixer, double Controller, double Detail, bool MixerFolded, double MinBody)
{
    /// <param name="total">The height there is for the main view and the panels.</param>
    /// <param name="mainMin">The main view's minimum.</param>
    /// <param name="largest">The most the screen can give; the Mixer folds when the minima need more.</param>
    public static BottomPanelFit Fit(double total, double mainMin, BottomPanel mixer, BottomPanel controller, BottomPanel detail,
        double largest = double.PositiveInfinity)
    {
        double minBody = mainMin + mixer.Least + controller.Least + detail.Least;
        bool folded = mixer.Shown && minBody > largest;
        if (folded)
        {
            minBody -= mixer.Least;
            mixer = default;
        }

        double over = mixer.Asked + controller.Asked + detail.Asked - (total - mainMin);
        double mixerHeight = GiveWay(mixer, ref over);
        double controllerHeight = GiveWay(controller, ref over);
        double detailHeight = GiveWay(detail, ref over);
        return new(mixerHeight, controllerHeight, detailHeight, folded, minBody);
    }

    private static double GiveWay(BottomPanel panel, ref double over)
    {
        double cut = Math.Clamp(over, 0, panel.Asked - (panel.Shown ? panel.Min : 0));
        over -= cut;
        return panel.Asked - cut;
    }
}
