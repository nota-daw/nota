// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.App.Input;
using Nota.Application.Input;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The keys, the scale or the chords to play (specs/151 US1). One drawn control, so a finger
/// can slide from key to key and several fingers play at once (R11). A key held here or typed is
/// solid orange; one that sounds for another reason has a line in the track's colour.</summary>
internal sealed class KeyboardSurface : Control
{
    private const double LineHeight = 4, LabelInset = 5, KeyRadius = 2, BlackLabelsFrom = 60;
    private static readonly IBrush BlackInk = NotaPalette.InkOn(NotaPalette.MiniKeyBlack);

    private readonly ControllerSession _session;
    private readonly DispatcherTimer _tick;
    private KeySurface _keys = KeySurface.Empty;
    private (SurfaceMode Mode, Size Size, int Octave, int Key) _planned;
    private ulong _soundLow, _soundHigh;

    public KeyboardSurface(ControllerSession session)
    {
        _session = session;
        ClipToBounds = true;
        Focusable = true;
        MinHeight = 24;
        AutomationProperties.SetName(this, Loc.T("controller.keyboard"));
        _tick = new(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, (_, _) => ReadSounding()) { IsEnabled = false };
    }

    public SurfaceMode Mode => _session.Settings.Current.ControllerMode switch
    {
        "scale" => SurfaceMode.Scale,
        "chords" => SurfaceMode.Chords,
        _ => SurfaceMode.Keys,
    };

    internal KeySurface Keys { get { Plan(); return _keys; } }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _session.Changed += InvalidateVisual;
        Input.Keys.Bindings.Changed += InvalidateVisual;
        _tick.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _tick.Stop();
        Input.Keys.Bindings.Changed -= InvalidateVisual;
        _session.Changed -= InvalidateVisual;
        _session.Surface.ReleaseAll();
        base.OnDetachedFromVisualTree(e);
    }

    private void Plan()
    {
        var want = (Mode, Bounds.Size, _session.Typed.Octave, _session.ProjectKey?.Code ?? -1);
        if (want == _planned) return;
        // The pitches move under the fingers, so what they held has to end first.
        _session.Surface.ReleaseAll();
        _planned = want;
        _keys = KeySurface.Plan(Mode, Bounds.Width, Bounds.Height, _session.Typed.Octave, _session.ProjectKey);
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

    private static bool All(SurfaceKey key, Func<int, bool> on)
    {
        foreach (int p in key.Pitches) if (!on(p)) return false;
        return true;
    }

    private bool Sounds(int pitch) => ((pitch < 64 ? _soundLow >> pitch : _soundHigh >> (pitch - 64)) & 1) != 0;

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

    private SurfaceKey? Walked()
    {
        foreach (var key in _keys.Keys) if (key.Pitches[0] == _cursor) return key;
        return null;
    }

    private SurfaceKey? First()
    {
        Plan();
        foreach (var key in _keys.Keys) if (key.Pitches[0] == KeySurface.OctaveStart(_session.Typed.Octave)) return key;
        return _keys.Keys.Count > 0 ? _keys.Keys[0] : null;
    }

    private void Walk(SurfaceKey? key)
    {
        _cursor = key?.Pitches[0];
        string name = Loc.T("controller.keyboard");
        if (key is not null) name += ", " + (key.Kind == SurfaceKeyKind.Chord ? key.Label : KeySurface.PitchName(key.Pitches[0]));
        AutomationProperties.SetName(this, name);
        InvalidateVisual();
    }

    // ---- drawing

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // so a press between two cells is ours
        if (!_session.Playable)
        {
            var none = Text(Loc.T("controller.nothing_to_play"), NotaType.Body, NotaPalette.TextTertiary, NotaFonts.Sans);
            ctx.DrawText(none, new((Bounds.Width - none.Width) / 2, (Bounds.Height - none.Height) / 2));
            return;
        }

        Plan();
        if (Mode == SurfaceMode.Keys) ctx.DrawRectangle(NotaPalette.Seam, null, new RoundedRect(new(Bounds.Size), NotaRadius.Bottom(NotaRadius.GroupValue)));
        IBrush track = ArrangementView.TrackBrush(_session.ColourIndex);
        foreach (var key in _keys.Keys)
        {
            bool held = All(key, _session.IsHeld), lit = !held && All(key, Sounds);
            if (key.Kind is SurfaceKeyKind.White or SurfaceKeyKind.Black) DrawPianoKey(ctx, key, held, lit ? track : null);
            else DrawCell(ctx, key, held, lit ? track : null);
        }
        if (Walked() is { Area: var at })
            ctx.DrawRectangle(null, new Pen(NotaPalette.TextPrimary, 1.5), new RoundedRect(new Rect(at.X, at.Y, at.Width, at.Height).Deflate(1.5), KeyRadius));
    }

    private void DrawPianoKey(DrawingContext ctx, SurfaceKey key, bool held, IBrush? line)
    {
        bool black = key.Kind == SurfaceKeyKind.Black;
        var a = key.Area;
        // The seam shows between white keys and around the black ones.
        var rect = black ? new Rect(a.X, a.Y, a.Width, a.Height) : new Rect(a.X, a.Y + 1, Math.Max(1, a.Width - 1), Math.Max(1, a.Height - 2));
        if (black) ctx.DrawRectangle(NotaPalette.Seam, null, new RoundedRect(rect, NotaRadius.Bottom(KeyRadius + 1)));
        var face = black ? new Rect(rect.X + 1, rect.Y, rect.Width - 2, rect.Height - 1) : rect;
        ctx.DrawRectangle(held ? NotaPalette.Accent : black ? NotaPalette.MiniKeyBlack : NotaPalette.MiniKeyWhite, null, new RoundedRect(face, NotaRadius.Bottom(KeyRadius)));
        if (line is not null) ctx.FillRectangle(line, new Rect(face.X, face.Bottom - LineHeight, face.Width, LineHeight));

        double bottom = face.Bottom - LabelInset;
        if (key.Label.Length > 0)
        {
            var name = Text(key.Label, NotaType.Eyebrow, held ? NotaPalette.InkOn(NotaPalette.Accent) : NotaPalette.TextTertiary, NotaFonts.Sans);
            ctx.DrawText(name, new(face.Center.X - name.Width / 2, bottom - name.Height));
            bottom -= name.Height + 1;
        }
        if (Letter(key.Pitches[0]) is not { Length: > 0 } letter || (black && Bounds.Height < BlackLabelsFrom)) return;
        var text = Text(letter, NotaType.Caption, held ? NotaPalette.InkOn(NotaPalette.Accent) : black ? BlackInk : NotaPalette.TextSecondary, NotaFonts.SansSemiBold);
        if (text.Width <= face.Width) ctx.DrawText(text, new(face.Center.X - text.Width / 2, bottom - text.Height));
    }

    private void DrawCell(DrawingContext ctx, SurfaceKey key, bool held, IBrush? line)
    {
        var rect = new Rect(key.Area.X, key.Area.Y, key.Area.Width, key.Area.Height);
        var round = new RoundedRect(rect, NotaRadius.CellValue);
        ctx.DrawRectangle(held ? NotaPalette.Accent : key.Kind == SurfaceKeyKind.Tonic ? NotaPalette.SurfaceHover : NotaPalette.SurfaceRaised, null, round,
            NotaDepth.Shadow(this, "Shadow.Lifted"));
        if (line is not null)
            using (ctx.PushClip(round))
                ctx.FillRectangle(line, new Rect(rect.X, rect.Bottom - LineHeight, rect.Width, LineHeight));

        IBrush ink = NotaPalette.InkOn(NotaPalette.Accent);
        bool chord = key.Kind == SurfaceKeyKind.Chord;
        var name = Text(key.Label, chord ? NotaType.Readout : NotaType.Body, held ? ink : chord || key.Kind == SurfaceKeyKind.Tonic ? NotaPalette.TextPrimary : NotaPalette.TextSecondary,
            chord || key.Kind == SurfaceKeyKind.Tonic ? NotaFonts.SansSemiBold : NotaFonts.Sans);
        var detail = key.Detail.Length > 0 && rect.Height > 44 ? Text(key.Detail, NotaType.Caption, held ? ink : NotaPalette.TextTertiary, NotaFonts.Sans) : null;
        double y = rect.Center.Y - (name.Height + (detail?.Height ?? 0)) / 2;
        ctx.DrawText(name, new(rect.Center.X - name.Width / 2, y));
        if (detail is not null) ctx.DrawText(detail, new(rect.Center.X - detail.Width / 2, y + name.Height));
    }

    // The computer key that plays a pitch now, as the user has bound it (FR-008).
    private string? Letter(int pitch)
    {
        int step = pitch - KeySurface.OctaveStart(_session.Typed.Octave);
        var notes = KeyActionCatalog.NoteKeys;
        return _session.Settings.Current.ControllerKeyLetters && step >= 0 && step < notes.Length ? Input.Keys.Bindings.Glyphs(notes[step].Id) : null;
    }

    private static NotaFormattedText Text(string text, double size, IBrush ink, Typeface face)
        => new NotaFormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, ink);
}
