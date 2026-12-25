// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>Sixteen pads (specs/151 US5), with a drum rack's names. One held here or typed is solid
/// orange; one that sounds for another reason wears the track's colour.</summary>
internal sealed class PadSurface(ControllerSession session) : NoteSurface(session, Loc.T("controller.tab_pads"))
{
    private const double InsetX = 5, InsetY = 3;

    private Dictionary<int, string>? _names;
    private bool _renamed = true;
    private Size _planned;

    /// <summary>Read the drum rack's pads again: another track, or a sound that was added or renamed.</summary>
    public void Sync()
    {
        var names = Session.Track is { Devices.InstrumentKind: (int)InstrumentKind.DrumRack } track ? DrumPads.ByNote(DrumPads.Scan(track.Rack)) : null;
        if (names is null ? _names is null : _names is not null && names.Count == _names.Count && names.All(n => _names.TryGetValue(n.Key, out var had) && had == n.Value)) return;
        (_names, _renamed) = (names, true);
        InvalidateVisual();
    }

    protected override KeySurface? Replan()
    {
        if (!_renamed && _planned == Bounds.Size) return null;
        (_renamed, _planned) = (false, Bounds.Size);
        return KeySurface.Pads(Bounds.Width, Bounds.Height, _names);
    }

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // so a press between two pads is ours
        var track = ArrangementView.TrackBrush(Session.ColourIndex);
        foreach (var pad in Keys.Keys)
        {
            bool held = Session.Playable && All(pad, Session.IsHeld), lit = !held && Session.Playable && All(pad, Sounds);
            SolidColorBrush face = held ? NotaPalette.Accent : lit ? track : ControllerKey.Rest;
            IBrush ink = held || lit ? NotaPalette.InkOn(face) : pad.Kind == SurfaceKeyKind.EmptyPad || !Session.Playable ? NotaPalette.TextDisabled : NotaPalette.TextSecondary;
            var rect = new Rect(pad.Area.X, pad.Area.Y, pad.Area.Width, pad.Area.Height);
            ctx.DrawRectangle(face, null, new RoundedRect(rect, NotaRadius.CellValue), NotaDepth.Shadow(this, "Shadow.Lifted"));
            var name = Text(pad.Label, NotaType.Eyebrow, ink, NotaFonts.Sans);
            name.MaxTextWidth = System.Math.Max(1, rect.Width - 2 * InsetX);
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            if (name.Height <= rect.Height) ctx.DrawText(name, new(rect.X + InsetX, System.Math.Max(rect.Y, rect.Bottom - InsetY - name.Height)));
        }
        if (Walked() is { Area: var at })
            ctx.DrawRectangle(null, new Pen(NotaPalette.TextPrimary, 1.5), new RoundedRect(new Rect(at.X, at.Y, at.Width, at.Height).Deflate(1), NotaRadius.CellValue));
    }
}
