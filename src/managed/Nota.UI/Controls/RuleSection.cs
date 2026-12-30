// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A device-card section (style guide, spec 038): pressed into the card — the section grey,
// a 1px inner edge and a soft inner shadow along the top, corner 7 — so a card reads as one
// raised surface holding a few recessed areas. Sections sit 10 apart and 8 from the card edge;
// the gaps are the card layout's. Graph windows and wells keep their own frame.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nota.UI;

/// <summary>A section of a device card, pressed into it. It frames its one child.</summary>
public sealed class RuleSection : Decorator
{
    // The inner edge line, kept clear of the content (inside any Padding).
    private static readonly Thickness Inset = new(1);

    /// <summary>False: only the pressed-in edge, no fill — for a section over a picture that
    /// paints the section's own surface itself (a plug-in card's window preview).</summary>
    public bool Filled { get => _filled; set { _filled = value; InvalidateVisual(); } }
    private bool _filled = true;

    /// <summary>An empty section.</summary>
    public RuleSection() => ClipToBounds = true;

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var pad = Padding + Inset;
        if (Child is not { } c) return new Size(pad.Left + pad.Right, pad.Top + pad.Bottom);
        c.Measure(availableSize.Deflate(pad));
        return c.DesiredSize.Inflate(pad);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is not { } c) return finalSize;
        var pad = Padding + Inset;
        c.Arrange(new Rect(finalSize).Deflate(pad));
        // Clip the child to the section's rounded inner edge, not its square bounds: a tab strip
        // or a well that paints its own background would otherwise fill the corners (#531).
        var key = (finalSize, pad);
        if (_clipKey != key || c.Clip is null)
        {
            _clipKey = key;
            double rad = Math.Max(0, NotaRadius.GroupValue - Inset.Left);
            var inner = new Rect(finalSize).Deflate(Inset).Translate(new Vector(-pad.Left, -pad.Top));
            c.Clip = new RectangleGeometry(inner, rad, rad);
        }
        return finalSize;
    }
    private (Size, Thickness)? _clipKey;

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        NotaDepth.Section(context, this, new RoundedRect(new Rect(Bounds.Size), NotaRadius.GroupValue), Filled);
    }
}
