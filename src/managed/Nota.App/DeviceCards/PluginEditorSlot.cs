// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The place in a device card, or in the panel above the chain, where an ARA plug-in's own editor
// is drawn (specs/155). The editor is a native window, so it is on top of everything Nota draws:
// the slot shows only the part that isn't scrolled away, and hides it while something in Nota's
// window lies over it. The slot can move from one parent to another in one go (a rebuilt card)
// without the editor closing.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.Engine;

namespace Nota.App;

internal sealed class PluginEditorSlot : UserControl
{
    private readonly DeviceChain _devices;
    private const double ScrollBarSize = 16;
    private const int TooLargeTicks = 10;

    private readonly Host _host;
    private readonly Panel _area;   // keeps the editor's size while the editor itself is hidden
    private readonly ScrollViewer _scroll;
    private readonly DispatcherTimer _watch;
    private Size _room;
    private Rect _shown = new(-1, -1, -1, -1);
    private bool _covered, _failed, _uncut, _moved;
    private int _tooLarge;

    /// <summary>The device's place in the chain: it can move while the editor is open.</summary>
    public int DeviceIndex { get; set; }

    /// <summary>The size the plug-in's editor took, or 0 × 0 while it isn't open.</summary>
    public Size EditorSize { get; private set; }

    /// <summary>Raised when the editor opened, or took another size.</summary>
    public event Action? EditorResized;
    /// <summary>Raised once when the editor can't be shown inside Nota's window: with true no plug-in's
    /// can on this system, with false this one is larger than its place and can't be cut to it.</summary>
    public event Action<bool>? Failed;
    /// <summary>Raised when the editor was closed, or opened in its own window, from elsewhere.</summary>
    public event Action? Lost;

    /// <summary>The editor is asked to fill the slot, whatever size that has (the panel); otherwise
    /// it is asked for the size the slot was made with (the card).</summary>
    public bool Fills { get; set; }

    public bool IsOpen => _host.IsAttached;

    /// <summary>Whether the system can show a part of the editor. macOS can't; tests turn it off.</summary>
    internal bool CanCut { get; set; } = true;

    /// <param name="room">What the editor is asked for first.</param>
    public PluginEditorSlot(DeviceChain devices, int deviceIndex, Size room)
    {
        _devices = devices;
        _room = room;
        DeviceIndex = deviceIndex;
        _host = new Host(this);
        _area = new Panel
        {
            Children = { _host }, Width = room.Width, Height = room.Height,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        _scroll = new ScrollViewer
        {
            Content = _area, AllowAutoHide = false, // a bar over the editor would be under its window
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Background = Brushes.Transparent; // found by the hit test when nothing covers it
        ClipToBounds = true;
        Content = _scroll;
        _watch = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, (_, _) => Watch());
        AttachedToVisualTree += (_, _) => { _moved = true; _shown = new(-1, -1, -1, -1); _watch.Start(); };
        DetachedFromVisualTree += (_, _) => _watch.Stop();
        LayoutUpdated += (_, _) => { if (IsOpen) ShowVisiblePart(lookForCovers: false); };
        SizeChanged += (_, e) => { if (Fills) Fit(e.NewSize); };
    }

    /// <summary>Closes the editor. The plug-in, its document and its edits stay.</summary>
    public void Close()
    {
        _watch.Stop();
        _host.Detach();
        EditorSize = default;
    }

    private double PixelScale => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;

    private void Fit(Size room)
    {
        if (room.Width < 1 || room.Height < 1) return;
        _room = room;
        if (!IsOpen || !Ask(room)) return;
        // Too large one way only: leave room for the scroll bar, so it doesn't scroll the other way too.
        if (EditorSize.Height > room.Height && EditorSize.Width <= room.Width) Ask(room.Deflate(new Thickness(0, 0, ScrollBarSize, 0)));
        else if (EditorSize.Width > room.Width && EditorSize.Height <= room.Height) Ask(room.Deflate(new Thickness(0, 0, 0, ScrollBarSize)));
    }

    // 0 x 0 only reads the size.
    private bool Ask(Size size)
    {
        double scale = PixelScale;
        int w = (int)Math.Round(size.Width * scale), h = (int)Math.Round(size.Height * scale);
        if (!_devices.ResizePluginEditor(DeviceIndex, ref w, ref h)) return false;
        Took(w, h, scale);
        return true;
    }

    private void Took(int width, int height, double scale)
    {
        var size = new Size(width / scale, height / scale);
        if (size == EditorSize) return;
        EditorSize = size;
        _area.Width = size.Width;
        _area.Height = size.Height;
        EditorResized?.Invoke();
    }

    private void Watch()
    {
        if (!IsOpen) return;
        if (Ask(default)) // the plug-in may resize itself
        {
            ShowVisiblePart(lookForCovers: true);
            // Avalonia hides the window on a move to another parent, and shows it again only once its place changes.
            if (_moved && _host.IsVisible) _moved = !_host.TryUpdateNativeControlPosition();
            return;
        }
        _host.Forget();
        EditorSize = default;
        Lost?.Invoke();
    }

    private void ShowVisiblePart(bool lookForCovers)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || VisibleIn(top, out var room) is not { } visible) return;
        if (_area.TranslatePoint(default, top) is not { } origin) return;
        var all = new Rect(_area.Bounds.Size);
        var part = visible.Translate(new Vector(-origin.X, -origin.Y)).Intersect(all);
        if (lookForCovers) _covered = part.Width >= 1 && part.Height >= 1 && Covered(top, visible);
        // Where a window can't be cut, one that would reach over its neighbours isn't shown.
        bool cut = part.Width < all.Width - 1 || part.Height < all.Height - 1;
        _host.IsVisible = part.Width >= 1 && part.Height >= 1 && !_covered && !(cut && _uncut);
        if (lookForCovers && NeverWhole(all.Size, room)) Fail(everywhere: false);
        if (part == _shown || !IsOpen) return;
        _shown = part;
        double scale = PixelScale;
        int x = (int)Math.Round(part.X * scale), y = (int)Math.Round(part.Y * scale);
        _uncut = !CanCut || !_devices.ClipPluginEditor(DeviceIndex, x, y,
            Math.Max(0, (int)Math.Round(part.Right * scale) - x), Math.Max(0, (int)Math.Round(part.Bottom * scale) - y));
        if (_uncut && cut) _host.IsVisible = false;
    }

    // An editor that can't be cut and is larger than its place would never show, so it goes to its own
    // window. Only after a while: the card or the panel may still be laid out for it.
    private bool NeverWhole(Size all, Size room)
    {
        bool large = _uncut && EditorSize.Width > 0 && (room.Width < all.Width - 1 || room.Height < all.Height - 1);
        _tooLarge = large ? _tooLarge + 1 : 0;
        return _tooLarge > TooLargeTicks;
    }

    // This slot's part of the window that no scroller or panel around it cuts off. `room` is the
    // most of it that could show, wherever they are scrolled to.
    private Rect? VisibleIn(TopLevel top, out Size room)
    {
        var area = new Rect(_scroll.Bounds.Size).Intersect(new Rect(_scroll.Viewport));
        room = area.Size;
        for (Visual v = _scroll; v != top;)
        {
            if (v.GetVisualParent() is not { } parent || v.TransformToVisual(parent) is not { } m) return null;
            area = area.TransformToAABB(m);
            if (parent.ClipToBounds || parent == top)
            {
                area = area.Intersect(new Rect(parent.Bounds.Size));
                room = room.Constrain(parent.Bounds.Size);
            }
            v = parent;
        }
        return area;
    }

    // Dialogs, notices and drag previews in Nota's own window lie under a native one. Only what
    // isn't laid out around the slot can be over it, so that is looked for from the slot outwards.
    private bool Covered(TopLevel top, Rect area)
    {
        for (Visual v = this; v != top && v.GetVisualParent() is { } parent; v = parent)
            foreach (var beside in parent.GetVisualChildren())
                if (beside != v && Over(beside, top, area)) return true;
        return false;
    }

    private bool Over(Visual visual, TopLevel top, Rect area)
    {
        if (!visual.IsVisible || visual.TransformToVisual(top) is not { } place) return false;
        var part = new Rect(visual.Bounds.Size).TransformToAABB(place).Intersect(area);
        bool overlaps = part.Width >= 1 && part.Height >= 1;
        if (overlaps && top.InputHitTest(part.Center, enabledElementsOnly: false) is Visual hit
            && hit != this && !this.IsVisualAncestorOf(hit) && !hit.IsVisualAncestorOf(this)) return true;
        if (!overlaps && visual.Bounds.Width > 0 && visual.Bounds.Height > 0) return false;
        foreach (var child in visual.GetVisualChildren()) if (Over(child, top, area)) return true;
        return false;
    }

    private void Fail(bool everywhere)
    {
        if (_failed) return;
        _failed = true;
        Close();
        Dispatcher.UIThread.Post(() => Failed?.Invoke(everywhere));
    }

    private sealed class Host(PluginEditorSlot slot) : NativeControlHost
    {
        public bool IsAttached { get; private set; }

        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            var window = base.CreateNativeControlCore(parent);
            double scale = slot.PixelScale;
            int w = (int)Math.Round(slot._room.Width * scale), h = (int)Math.Round(slot._room.Height * scale);
            try { IsAttached = slot._devices.AttachPluginEditor(slot.DeviceIndex, window.Handle, ref w, ref h); }
            catch (Exception e) when (e is EngineException or InvalidOperationException) { IsAttached = false; }
            slot._shown = new(-1, -1, -1, -1);
            if (IsAttached) Dispatcher.UIThread.Post(() =>
            {
                if (!IsAttached) return;
                slot.Took(w, h, scale);
                if (slot.Fills) slot.Fit(slot.Bounds.Size);
            });
            else slot.Fail(everywhere: true);
            return window;
        }

        protected override void DestroyNativeControlCore(IPlatformHandle control)
        {
            Detach();
            base.DestroyNativeControlCore(control);
        }

        /// <summary>The plug-in's side has closed it already.</summary>
        public void Forget() => IsAttached = false;

        public void Detach()
        {
            if (!IsAttached) return;
            IsAttached = false;
            try { slot._devices.DetachPluginEditor(slot.DeviceIndex); }
            catch (Exception e) when (e is EngineException or InvalidOperationException or ObjectDisposedException) { } // gone with its track
        }
    }
}
