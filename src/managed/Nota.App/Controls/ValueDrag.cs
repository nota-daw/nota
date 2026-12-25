// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Input;

namespace Nota.App;

/// <summary>
/// The shared pointer-drag rule for horizontal value controls (SliderTrack's value bar,
/// MiniFader — track volume, Master, sends). Right increases and the fill follows the
/// pointer along the bar; a vertical drag still works as on a knob (up increases, full
/// range over ~140px). Shift/Ctrl/⌘ makes either fine (#115, #1311).
/// </summary>
internal static class ValueDrag
{
    /// <summary>Fine-step divisor while Shift/Ctrl/⌘ is held.</summary>
    internal const double FineFactor = 10.0;

    /// <summary>True when the modifier keys ask for a fine step.</summary>
    internal static bool IsFine(KeyModifiers modifiers)
        => (modifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;

    /// <summary>The pointer delta for one move: right and up are positive.</summary>
    internal static (double dx, double dy) Delta(Point last, Point now)
        => (now.X - last.X, last.Y - now.Y);

    /// <summary>
    /// The normalised drag step for one pointer move: the pointer delta along the bar plus the
    /// vertical delta treated as a knob drag. <paramref name="spanX"/> is the bar width the
    /// drag maps across.
    /// </summary>
    internal static double Step(double dx, double dy, double spanX, bool fine)
        => (dx / Math.Max(spanX, 1) + dy / 140.0) / (fine ? FineFactor : 1.0);
}