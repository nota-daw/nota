// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Nota.Application.Displays;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The device display (specs/151 R8): the 128 × 48 dots of a <see cref="LedFrame"/> in the
/// track's colour. The picture fills the glass but for an equal bezel; the layout gives the glass
/// that shape (FR-024). It is painted again only when the frame, the colour or the size changes.</summary>
internal sealed class LedDisplay : Control
{
    // Black glass in every theme, as on the phone.
    private static readonly SolidColorBrush Glass = NotaPalette.Derived(() => Shade(NotaPalette.InkDark, 0.45));
    private const double SmallPitch = 3;   // under this many pixels a dot has no room to be round

    private static readonly LedFrame None = Message("NO DEVICES");

    private WriteableBitmap? _bitmap;
    private int[] _pixels = [];
    private byte[] _mask = [];
    private int[] _column = [], _row = [];
    private double _pitch;
    private byte[]? _shown;
    private LedFrame _frame;
    private Color _colour = NotaPalette.TextSecondary.Color;
    private bool _stale = true;

    public LedDisplay()
    {
        _frame = None;
        AutomationProperties.SetName(this, Loc.T("controller.display"));
    }

    /// <summary>How many times the picture was painted.</summary>
    internal int Paints { get; private set; }
    internal LedFrame Frame => _frame;
    internal Rect Picture => new Rect(Bounds.Size).Deflate(ControllerLayout.Bezel);

    /// <param name="rle">The picture, or null when the track has no devices.</param>
    /// <param name="track">The track's colour, lightened where it would be hard to see on black.</param>
    public void Show(byte[]? rle, Color track)
    {
        var colour = NotaPalette.Legible(track, Glass.Color, 6);
        if (ReferenceEquals(rle, _shown) && colour == _colour && (rle is not null || ReferenceEquals(_frame, None))) return;
        (_shown, _colour) = (rle, colour);
        _frame = rle is null ? None : LedFrame.FromRle4(rle) ?? None;
        Repaint();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Repaint();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _bitmap?.Dispose();
        _bitmap = null;
        _stale = true;
    }

    private void Repaint()
    {
        _stale = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Glass, new Pen(NotaPalette.Seam), new Rect(Bounds.Size).Deflate(0.5), NotaRadius.FieldValue, NotaRadius.FieldValue);
        var area = Picture;
        if (area.Width < 1 || area.Height < 1) return;
        double scale = TopLevel.GetTopLevel(this) is { } top ? top.RenderScaling * (this.TransformToVisual(top)?.M11 ?? 1) : 1;
        var size = new PixelSize(Math.Max(LedFrame.W, (int)Math.Round(area.Width * scale)), Math.Max(LedFrame.H, (int)Math.Round(area.Height * scale)));
        if (_bitmap is null || _bitmap.PixelSize != size) Measure(size);
        if (_stale) Paint();
        context.DrawImage(_bitmap!, new Rect(_bitmap!.Size), area);
    }

    // Which dot each pixel belongs to and how much of the round dot covers it.
    private void Measure(PixelSize size)
    {
        _bitmap?.Dispose();
        _bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        _pixels = new int[size.Width * size.Height];
        _mask = new byte[_pixels.Length];
        _pitch = size.Width / (double)LedFrame.W;
        double pitchY = size.Height / (double)LedFrame.H, radius = _pitch * (_pitch < SmallPitch ? 0.6 : 0.4);
        _column = Cells(size.Width, _pitch, LedFrame.W);
        _row = Cells(size.Height, pitchY, LedFrame.H);
        for (int y = 0; y < size.Height; y++)
            for (int x = 0; x < size.Width; x++)
            {
                double dx = x + 0.5 - (_column[x] + 0.5) * _pitch, dy = y + 0.5 - (_row[y] + 0.5) * pitchY;
                _mask[y * size.Width + x] = (byte)Math.Round(255 * Math.Clamp(radius - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1));
            }
        _stale = true;

        static int[] Cells(int pixels, double pitch, int cells)
        {
            var at = new int[pixels];
            for (int i = 0; i < pixels; i++) at[i] = Math.Min(cells - 1, (int)((i + 0.5) / pitch));
            return at;
        }
    }

    // A dot at its level, over a soft light from itself and its neighbours.
    private void Paint()
    {
        Span<int> colours = stackalloc int[256];
        for (int a = 0; a < 256; a++) colours[a] = a << 24 | _colour.R * a / 255 << 16 | _colour.G * a / 255 << 8 | _colour.B * a / 255;
        int width = _column.Length, height = _row.Length;
        Span<int> dot = stackalloc int[LedFrame.W], glow = stackalloc int[LedFrame.W];
        for (int y = 0, cell = -1; y < height; y++)
        {
            if (_row[y] != cell)
            {
                cell = _row[y];
                for (int c = 0; c < LedFrame.W; c++)
                {
                    int level = _frame[c, cell];
                    dot[c] = level == 0 ? 18 : 41 + 214 * level / LedFrame.Max;
                    int near = 2 * level + _frame[c - 1, cell] + _frame[c + 1, cell] + _frame[c, cell - 1] + _frame[c, cell + 1];
                    glow[c] = near * 46 / (6 * LedFrame.Max);
                }
            }
            for (int x = 0, at = y * width; x < width; x++, at++)
            {
                int c = _column[x], light = glow[c];
                _pixels[at] = colours[Math.Min(255, light + (dot[c] * _mask[at] + 127) / 255)];
            }
        }
        using (var target = _bitmap!.Lock())
            for (int y = 0; y < height; y++) Marshal.Copy(_pixels, y * width, target.Address + y * target.RowBytes, width);
        _stale = false;
        Paints++;
    }

    private static Color Shade(Color c, double k) => Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));

    private static LedFrame Message(string text)
    {
        var frame = new LedFrame();
        DisplayRenderer.Message(frame, text);
        return frame;
    }
}
