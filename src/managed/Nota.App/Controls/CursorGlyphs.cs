// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Media;
using Nota.UI;

namespace Nota.App;

// Cursor artwork from specs/151. All marks share a 32-unit grid and a contrast stroke.
internal static class CursorGlyphs
{
    internal static void Draw(DrawingContext ctx, EditIcon icon)
    {
        // Fixed keyline and face stay legible over both light and dark clip colours.
        var outline = NotaPalette.CursorOutline;
        var accent = NotaPalette.CursorAnchor;
        void Path(string data, double width, IBrush stroke, IBrush? fill = null)
        {
            var pen = new Pen(stroke, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            ctx.DrawGeometry(fill, pen, StreamGeometry.Parse(data));
        }
        void Mark(string data, double width)
        {
            Path(data, width + 2.6, outline);
            Path(data, width, NotaPalette.CursorFace);
        }
        switch (icon)
        {
            case EditIcon.Pencil:
            case EditIcon.Eraser:
            case EditIcon.Brush:
            case EditIcon.Line:
                var kind = icon switch
                {
                    EditIcon.Pencil => GlyphKind.Pencil,
                    EditIcon.Eraser => GlyphKind.Eraser,
                    EditIcon.Brush => GlyphKind.Brush,
                    _ => GlyphKind.LineTool
                };
                Glyph.DrawPath(ctx, kind, 4, 4, 24, outline, 4.6);
                Glyph.DrawPath(ctx, kind, 4, 4, 24, NotaPalette.CursorFace, 2);
                break;
            case EditIcon.Scissors:
                Mark("M10.7 4.5L20 20.5M21.3 4.5L12 20.5M5.9 23.2a3.6 3.6 0 1 0 7.2 0a3.6 3.6 0 1 0 -7.2 0ZM18.9 23.2a3.6 3.6 0 1 0 7.2 0a3.6 3.6 0 1 0 -7.2 0Z", 2.2);
                Path("M14.3 13a1.7 1.7 0 1 0 3.4 0a1.7 1.7 0 1 0 -3.4 0Z", 1.35, outline, accent);
                break;
            case EditIcon.Loop:
                Mark("M5 15V14C5 10.7 7.7 8 11 8H25M21 4L25 8L21 12M27 17V18C27 21.3 24.3 24 21 24H7M11 20L7 24L11 28", 2.1);
                break;
            case EditIcon.Stretch:
                Mark("M6 12.5L2.7 16L6 19.5M26 12.5L29.3 16L26 19.5", 2);
                Path("M8.75 16a7.25 7.25 0 1 0 14.5 0a7.25 7.25 0 1 0 -14.5 0Z", 4.4, outline, outline);
                Path("M8.75 16a7.25 7.25 0 1 0 14.5 0a7.25 7.25 0 1 0 -14.5 0Z", 2, NotaPalette.CursorFace);
                Path("M16 12V16L19 18", 1.9, NotaPalette.CursorFace);
                break;
            case EditIcon.Ratchet:
                Mark("M4 12H28V20H4Z M12 12V20M20 12V20", 2);
                Path("M12 6V9M20 6V9M12 23V26M20 23V26", 4.4, outline);
                Path("M12 6V9M20 6V9M12 23V26M20 23V26", 2, accent);
                break;
            case EditIcon.Mute:
                Mark("M5 13H27V19H5Z", 2.1);
                Mark("M7 26L25 6", 2.6);
                break;
            case EditIcon.Curve:
                Mark("M5 24C18 24 14 8 27 8", 2.2);
                Path("M13 16a3 3 0 1 0 6 0a3 3 0 1 0 -6 0Z", 1.35, outline, accent);
                break;
            case EditIcon.Grab:
                Path("M10 27C9.8 24 7.8 22 5.4 18.4L3.1 14.5C1.8 12 4.6 10.5 6.5 12.4L10 16.3L7.3 7.2C6.6 4.6 10 3.6 10.9 6L13.7 13.1L13.1 4.5C12.9 1.4 17 1.3 17.2 4.3L17.9 12.4L19.2 5.5C19.8 2.8 23.5 3.6 23.1 6.2L22 14.1L24.5 9.4C25.8 7 29.1 8.6 28.1 11.1L25.5 17.9C24.9 23.7 22.2 24.1 22.2 27L22.2 28.8H10Z", 1.65, outline, NotaPalette.CursorFace);
                Path("M13.6 17.5L14.3 21.8M18 17L18 21.5M22 17.5L21.3 21.4", 1.4, outline);
                break;
            case EditIcon.Grabbing:
                Path("M9.7 25.5C9.6 23.4 4 20.4 4 16L4 13.9C4 12 5.5 11 7.5 11.3L7.5 9.5C7.5 6.5 11.1 5.9 12.5 7.9C13.1 4.8 17.4 4.7 18 7.9C19.3 5.6 23.1 6.8 23 9.5C25.1 8.4 27.4 10.1 27 12.9L26.1 18.9C25.6 22.4 22.6 23.9 22.6 25.5V27H9.7Z", 1.65, outline, NotaPalette.CursorFace);
                Path("M7.5 11.3H13C16 11.3 16.1 15.4 13.3 15.7H10.3M12.5 8V11.3M18 8V12.8M23 9.5L22.6 13.3M13.3 15.7Q16.3 17 16 20", 1.4, outline);
                break;
            case EditIcon.ZoomIn:
            case EditIcon.ZoomOut:
                Mark("M19.5 19.5L27 27", 3.8);
                Mark("M4 13a9 9 0 1 0 18 0a9 9 0 1 0 -18 0Z", 2.2);
                Mark(icon == EditIcon.ZoomIn ? "M9.6 13H16.4M13 9.6V16.4" : "M9.6 13H16.4", 2);
                break;
        }
    }
}
