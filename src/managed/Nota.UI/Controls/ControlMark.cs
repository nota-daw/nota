// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A small mark an app can draw over the library's value controls and switches, such as
/// Nota's dot on a parameter with automation.</summary>
public static class ControlMark
{
    /// <summary>Called at the end of a control's drawing, in its own coordinates. Null draws nothing.
    /// Invalidate the control when its mark changes.</summary>
    public static Action<DrawingContext, Control>? Painter { get; set; }

    internal static void Draw(DrawingContext ctx, Control control) => Painter?.Invoke(ctx, control);
}
