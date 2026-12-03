// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Hides the OS cursor during vertical knob drag, reads pure TopLevel relative pointer deltas
// without per-frame warping (preventing subpixel / DPI warp-echo drift), recenters only at
// window/screen boundaries, and restores the cursor back onto the knob upon release.

using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nota.App;

/// <summary>Stateful tracker computing drift-free pointer deltas and boundary-only recenter warps.</summary>
internal sealed class KnobDragTracker
{
    private Point _lastPos;
    private Point? _warpTarget;

    public KnobDragTracker(Point startPos) => _lastPos = startPos;

    public bool Step(Point pos, Rect safeRect, out double dy, out Point? warpTo)
    {
        warpTo = null;
        if (_warpTarget is { } wt)
        {
            double distToWarpSq = (pos.X - wt.X) * (pos.X - wt.X) + (pos.Y - wt.Y) * (pos.Y - wt.Y);
            double distToLastSq = (pos.X - _lastPos.X) * (pos.X - _lastPos.X) + (pos.Y - _lastPos.Y) * (pos.Y - _lastPos.Y);
            if (distToWarpSq < distToLastSq)
            {
                // The cursor landed near/past the warp destination: rebase unconditionally to `wt`
                // regardless of elapsed delay or fast motion, preventing any backward jump.
                _lastPos = pos;
                _warpTarget = null;
                if (Math.Abs(pos.X - wt.X) <= 1.5 && Math.Abs(pos.Y - wt.Y) <= 1.5)
                {
                    dy = 0;
                    return false;
                }
                dy = wt.Y - pos.Y;
                return Math.Abs(dy) > 1e-6;
            }
        }

        dy = _lastPos.Y - pos.Y; // up = increase
        double dx = pos.X - _lastPos.X;
        _lastPos = pos;

        if (!_warpTarget.HasValue && safeRect.Width >= 90 && safeRect.Height >= 90)
        {
            double mx = Math.Clamp(safeRect.Width * 0.16, 24, 48);
            double my = Math.Clamp(safeRect.Height * 0.16, 24, 48);
            bool nearEdge = (pos.Y <= safeRect.Top + my && dy > 0)
                || (pos.Y >= safeRect.Bottom - my && dy < 0)
                || (pos.X <= safeRect.Left + mx && dx < 0)
                || (pos.X >= safeRect.Right - mx && dx > 0);
            if (nearEdge)
            {
                var target = new Point(Math.Round(safeRect.Center.X), Math.Round(safeRect.Center.Y));
                double minJump = Math.Max(48.0, Math.Min(safeRect.Width, safeRect.Height) * 0.25);
                if (Math.Max(Math.Abs(pos.X - target.X), Math.Abs(pos.Y - target.Y)) >= minJump)
                {
                    _warpTarget = target;
                    warpTo = target;
                }
            }
        }

        return Math.Abs(dy) > 1e-6;
    }
}

internal sealed class PlatformPointerLock : IDisposable
{
    private readonly Control _owner;
    private readonly TopLevel _topLevel;
    private readonly double _scale;
    private readonly Point _startTl;
    private readonly double _startMacX, _startMacY;
    private readonly int _startWinX, _startWinY;
    private readonly KnobDragTracker _tracker;
    private readonly Cursor? _prevCursor;
    private readonly bool _isMac, _isWin;
    private bool _disposed;

    private PlatformPointerLock(
        Control owner, TopLevel tl, double scale, Point startTl,
        double macX, double macY, int winX, int winY, bool isMac, bool isWin)
    {
        _owner = owner;
        _topLevel = tl;
        _scale = Math.Max(1.0, scale);
        _startTl = startTl;
        _startMacX = macX;
        _startMacY = macY;
        _startWinX = winX;
        _startWinY = winY;
        _tracker = new KnobDragTracker(startTl);
        _isMac = isMac;
        _isWin = isWin;
        _prevCursor = owner.Cursor;
        owner.Cursor = new Cursor(StandardCursorType.None);
    }

    public static PlatformPointerLock? TryStart(Control owner, PointerPressedEventArgs press)
    {
        var tl = TopLevel.GetTopLevel(owner);
        var handle = tl?.TryGetPlatformHandle();
        if (tl is null || handle is null || handle.Handle == IntPtr.Zero) return null;
        string? desc = handle.HandleDescriptor;
        Point startTl = press.GetPosition(tl);

        if (OperatingSystem.IsMacOS() && desc is "NSView" or "NSWindow")
        {
            if (!TryGetMacCursor(out double mx, out double my)) return null;
            _ = CGDisplayHideCursor(0);
            return new PlatformPointerLock(owner, tl, tl.RenderScaling, startTl, mx, my, 0, 0, isMac: true, isWin: false);
        }
        if (OperatingSystem.IsWindows() && desc is "HWND")
        {
            if (!GetCursorPos(out var pt)) return null;
            _ = ShowCursor(false);
            return new PlatformPointerLock(owner, tl, tl.RenderScaling, startTl, 0, 0, pt.X, pt.Y, isMac: false, isWin: true);
        }
        return null;
    }

    public bool TryConsumeDeltaY(PointerEventArgs e, out double dy)
    {
        dy = 0;
        if (_disposed) return false;

        Point pos = e.GetPosition(_topLevel);
        Rect safeRect = SafeWindowRect();
        bool moved = _tracker.Step(pos, safeRect, out dy, out Point? warpTo);
        if (warpTo is { } wt) WarpToTlPoint(wt);
        return moved;
    }

    private Rect SafeWindowRect()
    {
        // While Pointer.Capture is held, pointer coordinates continue uninterrupted across the full monitor;
        // warping at screen bounds rather than small device/popup window bounds keeps warps far (~400+ px)
        // from screen center so rapid drags never cross the warp midpoint.
        if (_topLevel is Window w && w.Screens.ScreenFromVisual(w) is { } scr)
        {
            Point tlPt = w.PointToClient(scr.WorkingArea.TopLeft);
            Point brPt = w.PointToClient(scr.WorkingArea.BottomRight);
            double x0 = Math.Min(tlPt.X, brPt.X), y0 = Math.Min(tlPt.Y, brPt.Y);
            double x1 = Math.Max(tlPt.X, brPt.X), y1 = Math.Max(tlPt.Y, brPt.Y);
            if (x1 > x0 + 180 && y1 > y0 + 180)
                return new Rect(x0, y0, x1 - x0, y1 - y0);
        }
        return new Rect(0, 0, _topLevel.Bounds.Width, _topLevel.Bounds.Height);
    }

    private void WarpToTlPoint(Point wt)
    {
        if (_isMac)
        {
            WarpMac(_startMacX + (wt.X - _startTl.X), _startMacY + (wt.Y - _startTl.Y));
        }
        else if (_isWin)
        {
            int wx = _startWinX + (int)Math.Round((wt.X - _startTl.X) * _scale);
            int wy = _startWinY + (int)Math.Round((wt.Y - _startTl.Y) * _scale);
            _ = SetCursorPos(wx, wy);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.Cursor = _prevCursor;
        if (_isMac)
        {
            WarpMac(_startMacX, _startMacY);
            _ = CGDisplayShowCursor(0);
        }
        else if (_isWin)
        {
            _ = SetCursorPos(_startWinX, _startWinY);
            _ = ShowCursor(true);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint { public double X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint { public int X, Y; }

    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(CoreGraphics)] private static extern IntPtr CGEventCreate(IntPtr source);
    [DllImport(CoreGraphics)] private static extern CGPoint CGEventGetLocation(IntPtr evt);
    [DllImport(CoreGraphics)] private static extern int CGWarpMouseCursorPosition(CGPoint newCursorPosition);
    [DllImport(CoreGraphics)] private static extern int CGAssociateMouseAndMouseCursorPosition([MarshalAs(UnmanagedType.I1)] bool connected);
    [DllImport(CoreGraphics)] private static extern int CGDisplayHideCursor(uint display);
    [DllImport(CoreGraphics)] private static extern int CGDisplayShowCursor(uint display);
    [DllImport(CoreFoundation)] private static extern void CFRelease(IntPtr cf);

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetCursorPos(out WinPoint pt);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool bShow);

    private static bool TryGetMacCursor(out double x, out double y)
    {
        IntPtr ev = CGEventCreate(IntPtr.Zero);
        if (ev == IntPtr.Zero) { x = y = 0; return false; }
        var p = CGEventGetLocation(ev);
        CFRelease(ev);
        x = p.X;
        y = p.Y;
        return true;
    }

    private static void WarpMac(double x, double y)
    {
        _ = CGAssociateMouseAndMouseCursorPosition(false);
        _ = CGWarpMouseCursorPosition(new CGPoint { X = x, Y = y });
        _ = CGAssociateMouseAndMouseCursorPosition(true);
    }
}
