// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Nota.Application.Input;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The keys, the scale or the chords to play (specs/151 US1). A key held here or typed is
/// solid orange; one that sounds for another reason has a line in the track's colour.</summary>
internal sealed class KeyboardSurface(ControllerSession session) : NoteSurface(session, Loc.T("controller.keyboard"))
{
    private const double LineHeight = 4, LabelInset = 5, KeyRadius = 2, BlackLabelsFrom = 60;
    private static readonly IBrush BlackInk = NotaPalette.InkOn(NotaPalette.MiniKeyBlack);

    private (SurfaceMode Mode, Size Size, int Octave, int Key) _planned;

    public SurfaceMode Mode => Session.Settings.Current.ControllerMode switch
    {
        "scale" => SurfaceMode.Scale,
        "chords" => SurfaceMode.Chords,
        _ => SurfaceMode.Keys,
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Input.Keys.Bindings.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Input.Keys.Bindings.Changed -= InvalidateVisual;
        base.OnDetachedFromVisualTree(e);
    }

    protected override KeySurface? Replan()
    {
        var want = (Mode, Bounds.Size, Session.Typed.Octave, Session.ProjectKey?.Code ?? -1);
        if (want == _planned) return null;
        _planned = want;
        return KeySurface.Plan(Mode, Bounds.Width, Bounds.Height, Session.Typed.Octave, Session.ProjectKey);
    }

    protected override SurfaceKey? First()
        => Keys.Keys.FirstOrDefault(k => k.Pitches[0] == KeySurface.OctaveStart(Session.Typed.Octave)) ?? base.First();

    // ---- drawing

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // so a press between two cells is ours
        if (!Session.Playable)
        {
            var none = Text(Loc.T("controller.nothing_to_play"), NotaType.Body, NotaPalette.TextTertiary, NotaFonts.Sans);
            ctx.DrawText(none, new((Bounds.Width - none.Width) / 2, (Bounds.Height - none.Height) / 2));
            return;
        }

        var keys = Keys.Keys;
        if (Mode == SurfaceMode.Keys) ctx.DrawRectangle(NotaPalette.Seam, null, new RoundedRect(new(Bounds.Size), NotaRadius.Bottom(NotaRadius.GroupValue)));
        IBrush track = ArrangementView.TrackBrush(Session.ColourIndex);
        foreach (var key in keys)
        {
            bool held = All(key, Session.IsHeld), lit = !held && All(key, Sounds);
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
        int step = pitch - KeySurface.OctaveStart(Session.Typed.Octave);
        var notes = KeyActionCatalog.NoteKeys;
        return Session.Settings.Current.ControllerKeyLetters && step >= 0 && step < notes.Length ? Input.Keys.Bindings.Glyphs(notes[step].Id) : null;
    }
}
