// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Locks and hides the OS cursor during vertical knob drag so adjusting Freq, Gain, Q, or
// other device knobs keeps the mouse anchored at the knob until release (with automatic
// safe fallback to unconstrained relative drag in headless / unsupported environments).

using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nota.App;

internal sealed class PlatformPointerLock : IDisposable
{
    private readonly Control _owner;
    private readonly double _scale;
    private readonly int _anchorX, _anchorY;
    private readonly double _macAnchorX, _macAnchorY;
    private readonly Cursor? _prevCursor;
    private readonly bool _isMac, _isWin;
    private bool _disposed;

    private PlatformPointerLock(Control owner, double scale, double macX, double macY, int winX, int winY, bool isMac, bool isWin)
    {
        _owner = owner;
        _scale = Math.Max(1.0, scale);
        _macAnchorX = macX;
        _macAnchorY = macY;
        _anchorX = winX;
        _anchorY = winY;
        _isMac = isMac;
        _isWin = isWin;
        _prevCursor = owner.Cursor;
        owner.Cursor = new Cursor(StandardCursorType.None);
    }

    public static PlatformPointerLock? TryStart(Control owner)
    {
        var tl = TopLevel.GetTopLevel(owner);
        var handle = tl?.TryGetPlatformHandle();
        if (tl is null || handle is null || handle.Handle == IntPtr.Zero) return null;
        string? desc = handle.HandleDescriptor;

        if (OperatingSystem.IsMacOS() && desc is "NSView" or "NSWindow")
        {
            if (!TryGetMacCursor(out double mx, out double my)) return null;
            _ = CGDisplayHideCursor(0);
            return new PlatformPointerLock(owner, tl.RenderScaling, mx, my, 0, 0, isMac: true, isWin: false);
        }
        if (OperatingSystem.IsWindows() && desc is "HWND")
        {
            if (!GetCursorPos(out var pt)) return null;
            _ = ShowCursor(false);
            return new PlatformPointerLock(owner, tl.RenderScaling, 0, 0, pt.X, pt.Y, isMac: false, isWin: true);
        }
        return null;
    }

    public bool ConsumeDeltaY(out double dy)
    {
        dy = 0;
        if (_disposed) return false;
        if (_isMac)
        {
            if (!TryGetMacCursor(out double cx, out double cy)) return false;
            dy = _macAnchorY - cy;
            if (Math.Abs(dy) < 0.01 && Math.Abs(cx - _macAnchorX) < 0.01) return false;
            WarpMac(_macAnchorX, _macAnchorY);
            return Math.Abs(dy) >= 0.01;
        }
        if (_isWin)
        {
            if (!GetCursorPos(out var pt)) return false;
            dy = (_anchorY - pt.Y) / _scale;
            if (Math.Abs(dy) < 0.01 && pt.X == _anchorX) return false;
            _ = SetCursorPos(_anchorX, _anchorY);
            return Math.Abs(dy) >= 0.01;
        }
        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.Cursor = _prevCursor;
        if (_isMac)
        {
            WarpMac(_macAnchorX, _macAnchorY);
            _ = CGDisplayShowCursor(0);
        }
        else if (_isWin)
        {
            _ = SetCursorPos(_anchorX, _anchorY);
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
