// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Nota.Application.Editing.EditTools;
using Nota.UI;

namespace Nota.App;

/// <summary>UI-thread native cursors. The 32-unit artwork and hotspots scale together.</summary>
internal static class EditCursors
{
    private static readonly Dictionary<(EditIcon, int), Cursor> Cache = new();

    internal static Cursor EditCursor(this Control view, EditIcon icon)
    {
        int size = PixelSize(TopLevel.GetTopLevel(view)?.RenderScaling ?? 1, OperatingSystem.IsMacOS());
        if (Cache.TryGetValue((icon, size), out var cached)) return cached;
        try
        {
            using var image = Render(icon, size, out var hotspot);
            return Cache[(icon, size)] = new Cursor(image, hotspot);
        }
        catch (NotSupportedException) { return Cache[(icon, size)] = Cursor.Default; }
    }

    // Avalonia hands macOS a PNG without a DPI, so AppKit reads its pixels as points and scales
    // them for Retina itself. Scaling here as well would double the cursor.
    internal static int PixelSize(double renderScaling, bool pointSized) =>
        pointSized ? 32 : Math.Clamp((int)Math.Round(32 * renderScaling), 32, 128);

    // Observe keys at the window even when another child has focus. Only the hovered
    // editor subscribes. A capture keeps its chosen cursor until the gesture finishes.
    internal static void WatchCursor(this Control view, Action<Point, KeyModifiers> hover)
    {
        TopLevel? root = null;
        Point point = default;
        KeyModifiers mods = default;
        void Refresh()
        {
            if (root != null && view.IsPointerOver && view.IsEffectivelyEnabled && new Rect(view.Bounds.Size).Contains(point))
                hover(point, mods);
        }
        void KeyChanged(object? sender, KeyEventArgs e)
        {
            if (mods == e.KeyModifiers) return;
            mods = e.KeyModifiers;
            Refresh();
        }
        void Leave()
        {
            if (root == null) return;
            root.RemoveHandler(InputElement.KeyDownEvent, KeyChanged);
            root.RemoveHandler(InputElement.KeyUpEvent, KeyChanged);
            ClipToolPrefs.Changed -= Refresh;
            root = null;
        }
        void Track(object? sender, PointerEventArgs e)
        {
            point = e.GetPosition(view);
            mods = e.KeyModifiers;
        }
        view.PointerEntered += (s, e) =>
        {
            Track(s, e);
            if (root != null || (root = TopLevel.GetTopLevel(view)) == null) return;
            root.AddHandler(InputElement.KeyDownEvent, KeyChanged, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
            root.AddHandler(InputElement.KeyUpEvent, KeyChanged, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
            ClipToolPrefs.Changed += Refresh;
            Refresh();
        };
        view.AddHandler(InputElement.PointerMovedEvent, Track, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        view.AddHandler(InputElement.PointerReleasedEvent, (s, e) =>
        {
            Track(s, e);
            Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        view.PointerExited += (_, _) => Leave();
        view.DetachedFromVisualTree += (_, _) => Leave();
        view.PointerCaptureLost += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
    }

    internal static Cursor LaneCursor(this Control view, EditTool tool, bool hit) => tool switch
    {
        EditTool.Draw => view.EditCursor(EditIcon.Pencil),
        EditTool.Line => view.EditCursor(EditIcon.Line),
        EditTool.Paint => view.EditCursor(EditIcon.Brush),
        EditTool.Erase when hit && ClipToolPrefs.Erase.Lanes => view.EditCursor(EditIcon.Eraser),
        _ => Cursor.Default
    };

    internal static RenderTargetBitmap Render(EditIcon icon, int size, out PixelPoint hotspot)
    {
        var (x, y) = Hotspot(icon);
        double scale = size / 32.0;
        hotspot = new PixelPoint((int)Math.Round(x * scale), (int)Math.Round(y * scale));
        var image = new RenderTargetBitmap(new PixelSize(size, size));
        using var ctx = image.CreateDrawingContext();
        using var transform = ctx.PushTransform(Matrix.CreateScale(scale, scale));
        CursorGlyphs.Draw(ctx, icon);
        return image;
    }

    private static (int, int) Hotspot(EditIcon icon) => icon switch
    {
        EditIcon.Pencil => (8, 24),
        EditIcon.Eraser => (12, 23),
        EditIcon.Brush => (9, 24),
        EditIcon.Line => (10, 22),
        EditIcon.Scissors => (16, 13),
        EditIcon.ZoomIn or EditIcon.ZoomOut => (13, 13),
        _ => (16, 16)
    };
}
