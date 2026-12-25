// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>A drawn control to play notes on (specs/151 R11): the keyboard and the pads. One control
/// for all its keys, so a finger can slide from key to key and several fingers play at once.</summary>
internal abstract class NoteSurface : Control
{
    private readonly ControllerSession _session;
    private readonly DispatcherTimer _tick;
    private readonly string _name;
    private KeySurface _keys = KeySurface.Empty;
    private ulong _soundLow, _soundHigh;

    protected NoteSurface(ControllerSession session, string name)
    {
        (_session, _name) = (session, name);
        ClipToBounds = true;
        Focusable = true;
        MinHeight = 24;
        AutomationProperties.SetName(this, name);
        _tick = new(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, (_, _) => ReadSounding()) { IsEnabled = false };
    }

    protected ControllerSession Session => _session;
    internal KeySurface Keys { get { Plan(); return _keys; } }

    /// <summary>The keys for this moment, or null when they are the ones there were.</summary>
    protected abstract KeySurface? Replan();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _session.Changed += InvalidateVisual;
        _tick.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _tick.Stop();
        _session.Changed -= InvalidateVisual;
        _session.Surface.ReleaseAll();
        base.OnDetachedFromVisualTree(e);
    }

    private void Plan()
    {
        if (Replan() is not { } keys) return;
        // The pitches move under the fingers, so what they held has to end first.
        // Another name moves nothing.
        if (!keys.Keys.Select(k => (k.Pitches[0], k.Area)).SequenceEqual(_keys.Keys.Select(k => (k.Pitches[0], k.Area)))
            || !keys.Keys.SelectMany(k => k.Pitches).SequenceEqual(_keys.Keys.SelectMany(k => k.Pitches))) _session.Surface.ReleaseAll();
        _keys = keys;
    }

    // What the track's instrument is held on, whoever plays it (FR-009).
    private ulong _heldLow, _heldHigh;
    private void ReadSounding()
    {
        if (!IsEffectivelyVisible) return;
        ulong low = 0, high = 0, heldLow = 0, heldHigh = 0;
        if (_session.Playable) _session.Track?.ReadSoundingNotes(out low, out high);
        for (int p = 0; p < 128; p++)
            if (_session.IsHeld(p)) { if (p < 64) heldLow |= 1UL << p; else heldHigh |= 1UL << (p - 64); }
        if ((low, high, heldLow, heldHigh) == (_soundLow, _soundHigh, _heldLow, _heldHigh)) return;
        (_soundLow, _soundHigh, _heldLow, _heldHigh) = (low, high, heldLow, heldHigh);
        InvalidateVisual();
    }

    protected static bool All(SurfaceKey key, Func<int, bool> on)
    {
        foreach (int p in key.Pitches) if (!on(p)) return false;
        return true;
    }

    protected bool Sounds(int pitch) => ((pitch < 64 ? _soundLow >> pitch : _soundHigh >> (pitch - 64)) & 1) != 0;

    // ---- playing

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_session.Playable || (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)) return;
        Plan();
        Walk(null);
        e.Pointer.Capture(this);
        _session.Surface.Down(e.Pointer.Id, _session.Focus.TrackId, Under(e), _session.Typed.VelocityLevel);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_session.Surface.Move(e.Pointer.Id, Under(e), _session.Typed.VelocityLevel)) InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Lift(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Lift(e.Pointer);
    }

    private void Lift(IPointer pointer)
    {
        _session.Surface.Up(pointer.Id);
        InvalidateVisual();
    }

    private System.Collections.Generic.IReadOnlyList<int> Under(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        return _keys.At(at.X, at.Y)?.Pitches ?? [];
    }

    // ---- the computer keyboard: Tab comes here, arrows walk the keys, Space or Enter plays one

    private const int KeyboardPointer = -1;
    private int? _cursor;   // the walked key's first pitch; none while the mouse is used

    /// <summary>The key press belongs to the walked key, although Space and Enter are the transport's
    /// elsewhere. While it holds a note it stays ours, also after the mouse took the walk away.</summary>
    internal bool Takes(Key key, KeyModifiers modifiers) => key is Key.Space or Key.Enter
        && (_session.Surface.IsDown(KeyboardPointer) || (_cursor is not null && modifiers == KeyModifiers.None));

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional) Walk(Walked() ?? First());
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _session.Surface.Up(KeyboardPointer);
        Walk(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || !_session.Playable) return;
        (int right, int down) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if ((right, down) != (0, 0))
        {
            Plan();
            _session.Surface.Up(KeyboardPointer);
            if ((Walked() ?? First()) is { } from) Walk(_keys.Beside(from, right, down) ?? from);
        }
        else if (Takes(e.Key, e.KeyModifiers))
        {
            Plan();
            // A held key repeats: it plays once.
            if (Walked() is { } key && !_session.Surface.IsDown(KeyboardPointer))
                _session.Surface.Down(KeyboardPointer, _session.Focus.TrackId, key.Pitches, _session.Typed.VelocityLevel);
        }
        else return;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (!Takes(e.Key, e.KeyModifiers)) return;
        _session.Surface.Up(KeyboardPointer);
        InvalidateVisual();
        e.Handled = true;
    }

    protected SurfaceKey? Walked()
    {
        foreach (var key in _keys.Keys) if (key.Pitches[0] == _cursor) return key;
        return null;
    }

    /// <summary>Where the walk begins.</summary>
    protected virtual SurfaceKey? First()
    {
        Plan();
        return _keys.Keys.Count > 0 ? _keys.Keys[0] : null;
    }

    private void Walk(SurfaceKey? key)
    {
        _cursor = key?.Pitches[0];
        string name = _name;
        if (key is not null) name += ", " + (key.Kind is SurfaceKeyKind.Chord or SurfaceKeyKind.Pad ? key.Label : KeySurface.PitchName(key.Pitches[0]));
        AutomationProperties.SetName(this, name);
        InvalidateVisual();
    }

    protected static NotaFormattedText Text(string text, double size, IBrush ink, Typeface face)
        => new NotaFormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, ink);
}
