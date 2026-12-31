// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Small UI glyphs drawn as geometry. The almanac bans emoji and icon fonts: a shape is
// built from geometry or a thin stroke, never typed as a character — a character takes
// whatever face the OS falls back to (Geist has no ■ ▾ ✓), so its size and weight drift
// from the text around it. Use Glyph as a control, or Glyph.Draw inside a Render.
//
// Transport shapes follow the almanac exactly: Stop a 10px square with radius 1, Record an
// 11px circle, Play an 11×14 triangle. Everything else is a stroke of 1.6 units on the 24 grid.
//
// This is the app's one icon set (spec 012): no icon is drawn outside this file. Kinds below
// "Path kinds" are path data on a 24-unit grid, scaled as a whole to the requested size (never
// stretched to their own bounds, so a wide and a tall icon keep their optical balance). Their
// stroke parts take the shared pen — round caps and joins, max(1, size × 1.6/24) — and
// their fill parts take the ink.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>The icons <see cref="Glyph"/> draws.</summary>
public enum GlyphKind
{
    /// <summary>Play.</summary>
    Play,
    /// <summary>Stop.</summary>
    Stop,
    /// <summary>Record.</summary>
    Record,
    /// <summary>Record ring.</summary>
    RecordRing,
    /// <summary>Close.</summary>
    Close,
    /// <summary>Check.</summary>
    Check,
    /// <summary>Cross.</summary>
    Cross,
    /// <summary>Chevron down.</summary>
    ChevronDown,
    /// <summary>Chevron up.</summary>
    ChevronUp,
    /// <summary>Chevron left.</summary>
    ChevronLeft,
    /// <summary>Chevron right.</summary>
    ChevronRight,
    // filled small triangles (◀ ▶ as "move")
    /// <summary>Step left.</summary>
    StepLeft,
    /// <summary>Step right.</summary>
    StepRight,
    /// <summary>Edit.</summary>
    Edit,
    /// <summary>Freeze.</summary>
    Freeze,
    /// <summary>Pop out.</summary>
    PopOut,
    /// <summary>Cycle.</summary>
    Cycle,
    /// <summary>Dot.</summary>
    Dot,
    /// <summary>Bypass.</summary>
    Bypass,
    /// <summary>Plus.</summary>
    Plus,
    /// <summary>Grip.</summary>
    Grip,
    /// <summary>Minus.</summary>
    Minus,
    /// <summary>Input monitoring.</summary>
    Headphones,
    // Context-menu icons
    /// <summary>Copy.</summary>
    Copy,
    /// <summary>Cut.</summary>
    Cut,
    /// <summary>Paste.</summary>
    Paste,
    /// <summary>Trash.</summary>
    Trash,
    /// <summary>Duplicate.</summary>
    Duplicate,
    /// <summary>Split.</summary>
    Split,
    /// <summary>Consolidate.</summary>
    Consolidate,
    /// <summary>Stems.</summary>
    Stems,
    /// <summary>Reverse.</summary>
    Reverse,
    /// <summary>Folder.</summary>
    Folder,
    /// <summary>Ungroup.</summary>
    Ungroup,
    /// <summary>Palette.</summary>
    Palette,
    /// <summary>Note.</summary>
    Note,
    /// <summary>Input.</summary>
    Input,
    /// <summary>Arrow.</summary>
    Arrow,
    /// <summary>Grid.</summary>
    Grid,
    /// <summary>Select.</summary>
    Select,
    /// <summary>Save.</summary>
    Save,
    /// <summary>List.</summary>
    List,
    /// <summary>Compare.</summary>
    Compare,
    /// <summary>Flatten.</summary>
    Flatten,
    // Path kinds (24-unit grid, see Paths)
    /// <summary>Arrangement.</summary>
    Arrangement,
    /// <summary>Session.</summary>
    Session,
    /// <summary>Modular.</summary>
    Modular,
    /// <summary>Keyboard.</summary>
    Keyboard,
    /// <summary>Sliders.</summary>
    Sliders,
    /// <summary>Downloads.</summary>
    Downloads,
    /// <summary>Star.</summary>
    Star,
    /// <summary>Star filled.</summary>
    StarFilled,
    /// <summary>Bookmark.</summary>
    Bookmark,
    /// <summary>Doc.</summary>
    Doc,
    /// <summary>Midi.</summary>
    Midi,
    /// <summary>Map.</summary>
    Map,
    /// <summary>History.</summary>
    History,
    /// <summary>Sidebar.</summary>
    Sidebar,
    /// <summary>Options.</summary>
    Options,
    /// <summary>Search.</summary>
    Search,
    /// <summary>Caret right.</summary>
    CaretRight,
    /// <summary>Caret down.</summary>
    CaretDown,
    /// <summary>Levels.</summary>
    Levels,
    /// <summary>Gamepad.</summary>
    Gamepad,
    /// <summary>Phone.</summary>
    Phone,
    /// <summary>Plug.</summary>
    Plug,
    /// <summary>Library.</summary>
    Library,
    /// <summary>Appearance.</summary>
    Appearance,
    /// <summary>Shortcuts.</summary>
    Shortcuts,
    /// <summary>Midi port.</summary>
    MidiPort,
    /// <summary>Action.</summary>
    Action,
    /// <summary>Track.</summary>
    Track,
    /// <summary>Device.</summary>
    Device,
    /// <summary>Preset.</summary>
    Preset,
    /// <summary>Patch.</summary>
    Patch,
    /// <summary>Patch cable.</summary>
    PatchCable,
    /// <summary>Loop.</summary>
    Loop,
    /// <summary>Overdub.</summary>
    Overdub,
    /// <summary>Replace.</summary>
    Replace,
    /// <summary>Speaker.</summary>
    Speaker,
    /// <summary>Speaker mute.</summary>
    SpeakerMute,
    /// <summary>Speaker low.</summary>
    SpeakerLow,
    /// <summary>Speaker high.</summary>
    SpeakerHigh,
    /// <summary>Metronome.</summary>
    Metronome,
    /// <summary>Follow.</summary>
    Follow,
    /// <summary>Snap.</summary>
    Snap,
    /// <summary>Automation.</summary>
    Automation,
    /// <summary>Mixer.</summary>
    Mixer,
    /// <summary>Apple.</summary>
    Apple,
    /// <summary>Windows.</summary>
    Windows,
    /// <summary>Linux.</summary>
    Linux,
    /// <summary>Chain link.</summary>
    ChainLink,
    /// <summary>Update.</summary>
    Update,
    /// <summary>A track that is switched off (specs/153).</summary>
    Power,
    /// <summary>A solo-safe track (specs/156).</summary>
    Shield,
    /// <summary>A clip an ARA plug-in plays: three pitches and the steps between them (specs/155).</summary>
    Ara,
    // Settings → Outputs and Language
    /// <summary>Output.</summary>
    Output,
    /// <summary>Globe.</summary>
    Globe,
    // a reference (read-only) clip in the multi-clip editor, and the unlocked toggle
    /// <summary>Lock.</summary>
    Lock,
    /// <summary>Lock open.</summary>
    LockOpen,
    /// <summary>Settings › Experimental: features that are still being tried out.</summary>
    Flask,
    /// <summary>PopOut's opposite: bring a floating window back into the main one.</summary>
    DockIn,
    // an arrow turning back, and forward again (the on-screen controller's transport)
    /// <summary>Undo.</summary>
    Undo,
    /// <summary>Redo.</summary>
    Redo,
    // a panel filling the window, and back to its split
    /// <summary>Expand.</summary>
    Expand,
    /// <summary>Shrink.</summary>
    Shrink,
    /// <summary>The Session toolbar's key that turns the grid: scenes down ↔ across (specs/108).</summary>
    TurnGrid,
    // the Files browse view: home folder, a drive, an audio file (spec 092)
    /// <summary>Home.</summary>
    Home,
    /// <summary>Drive.</summary>
    Drive,
    /// <summary>Audio file.</summary>
    AudioFile,
    /// <summary>The transport bar's Menu key: the whole app menu on Windows / Linux (#518).</summary>
    Menu,
    /// <summary>The transport bar's overflow key: what the bar had no room for (#520).</summary>
    More,
    /// <summary>The Assistant panel's key: a speech bubble with a question mark (specs/098).</summary>
    Assistant,
    /// <summary>Meter track.</summary>
    MeterTrack,
    /// <summary>Eye.</summary>
    Eye,
    /// <summary>Eye off.</summary>
    EyeOff,
    /// <summary>Three quarters of a ring: something is running (turned while it runs).</summary>
    Spinner,
    /// <summary>An arrow up: send the message (the Assistant's input).</summary>
    Send,
    // the clip editor's side-panel toggle, with the panel on that side (specs/125)
    /// <summary>Panel left.</summary>
    PanelLeft,
    /// <summary>Panel right.</summary>
    PanelRight,
    /// <summary>Settings › Layout (specs/138): a window with its bottom panel filled.</summary>
    LayoutPanels,
    /// <summary>Clip side panel › Clip: a clip with its name band.</summary>
    SectionClip,
    /// <summary>Clip side panel › Notes: three note bars.</summary>
    SectionNotes,
    /// <summary>Clip side panel › Scale: a piece of keyboard.</summary>
    SectionScale,
    // piano roll: fit the range, hide unused rows
    /// <summary>Fit notes.</summary>
    FitNotes,
    /// <summary>Fold notes.</summary>
    FoldNotes,
    /// <summary>Piano roll: the lane area under the notes (velocity bars).</summary>
    Lanes,
    /// <summary>Clip side panel › Display: a screen.</summary>
    SectionDisplay,
    /// <summary>Clip side panel › Generate: a four-point spark.</summary>
    SectionGenerate,
    /// <summary>Clip side panel › Playback: play in a ring.</summary>
    SectionPlayback,
    /// <summary>Clip side panel › Warp: a wave between two markers.</summary>
    SectionWarp,
    /// <summary>Clip side panel › Points: two points and the line through them (specs/146).</summary>
    SectionPoints,
    /// <summary>Clip side panel › Transform: a frame with its four handles (specs/146).</summary>
    SectionTransform,
    /// <summary>Clip side panel › Shapes: one round wave (specs/146).</summary>
    SectionShapes,
    /// <summary>Clip side panel › Clean up: a jagged line over a smooth one (specs/146).</summary>
    SectionCleanUp,
    // Shapes › what to insert (specs/146)
    /// <summary>Shape ramp.</summary>
    ShapeRamp,
    /// <summary>Shape sine.</summary>
    ShapeSine,
    /// <summary>Shape triangle.</summary>
    ShapeTriangle,
    /// <summary>Shape square.</summary>
    ShapeSquare,
    /// <summary>Shape adsr.</summary>
    ShapeAdsr,
    /// <summary>Clip editor palette › Select: the arrow pointer (specs/125).</summary>
    Pointer,
    /// <summary>Clip editor palette › Draw: a pencil.</summary>
    Pencil,
    /// <summary>Clip editor palette › Erase: an eraser over its line.</summary>
    Eraser,
    /// <summary>Clip editor palette › Paint: a brush laying a row of dabs.</summary>
    Brush,
    /// <summary>Clip editor palette › Line: a line between two end points.</summary>
    LineTool,
    /// <summary>Clip editor palette › Mute: a note bar struck through.</summary>
    MuteNote,
    /// <summary>Card editor palette › Knob: a ring with its pointer (specs/127).</summary>
    CardKnob,
    /// <summary>Card editor palette › Value bar: a bar with its value line.</summary>
    CardBar,
    /// <summary>Card editor palette › Switch: a track with its knob to the right.</summary>
    CardSwitch,
    /// <summary>Card editor palette › Segments: a strip cut in three.</summary>
    CardSegments,
    /// <summary>Card editor palette › Dropdown: a field with a caret.</summary>
    CardMenu,
    /// <summary>Card editor palette › Number: a field with 12 in it.</summary>
    CardNumber,
    /// <summary>Card editor palette › Label: a T.</summary>
    CardLabel,
    /// <summary>Card editor palette › Section: a frame with its title.</summary>
    CardSection,
    /// <summary>Card editor palette › Meter: an upright bar, filled part way.</summary>
    CardMeter,
    /// <summary>Card editor palette › Scope: a wave in a frame.</summary>
    CardScope,
}

/// <summary>An icon, drawn in the ink of the text around it.</summary>
public sealed class Glyph : Control
{
    /// <summary>The ten filter types drawn as their response in a 22 × 12 box (EQ-8 and
    /// Dynamic EQ-8 band row): low cut, low shelf, bell, notch, high shelf, high cut,
    /// band pass, tilt shelf, flat tilt, all pass.</summary>
    internal static readonly Geometry[] FilterShapes =
    {
        Geometry.Parse("M1,11 C4,4 6,3 10,3 L21,3"),
        Geometry.Parse("M1,3 L5,3 C9,3 11,9 15,9 L21,9"),
        Geometry.Parse("M1,9 L5,9 C8,9 9,3 11,3 C13,3 14,9 17,9 L21,9"),
        Geometry.Parse("M1,3 L7,3 C9,3 10,11 11,11 C12,11 13,3 15,3 L21,3"),
        Geometry.Parse("M1,9 L7,9 C11,9 13,3 17,3 L21,3"),
        Geometry.Parse("M1,3 L12,3 C16,3 18,4 21,11"),
        Geometry.Parse("M1,11 L5,11 C8,11 9,3 11,3 C13,3 14,11 17,11 L21,11"),
        Geometry.Parse("M1,10 L5,10 C9,10 13,2 17,2 L21,2"),
        Geometry.Parse("M1,10 L21,2 M11,4.5 L11,7.5"),
        Geometry.Parse("M1,6 L5,6 C7,6 8,2 10,2 C11.5,2 10.5,10 12,10 C14,10 15,6 17,6 L21,6"),
    };

    /// <summary>The ink.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Glyph>();

    /// <summary>Which icon.</summary>
    public static readonly StyledProperty<GlyphKind> KindProperty = AvaloniaProperty.Register<Glyph, GlyphKind>(nameof(Kind), GlyphKind.Dot);

    /// <summary>The side of the square box, or 0 for the natural size.</summary>
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Glyph, double>(nameof(Size));

    /// <summary>The shape. Setting it also sets the glyph's natural size (transport shapes
    /// have fixed almanac sizes; the rest are square at the size given).</summary>
    public GlyphKind Kind
    {
        get => GetValue(KindProperty);
        set { SetValue(KindProperty, value); Resize(); }
    }

    /// <summary>A square box of this size (0 = the natural size).</summary>
    public double Size { get => GetValue(SizeProperty); set { SetValue(SizeProperty, value); Resize(); } }

    private void Resize()
    {
        double size = Size;
        (Width, Height) = size > 0 ? (size, size) : Kind switch
        {
            GlyphKind.Play => (11, 14),
            GlyphKind.Stop => (10, 10),
            GlyphKind.Record or GlyphKind.RecordRing => (11, 11),
            _ when Paths.ContainsKey(Kind) => (16, 16),
            _ => (10, 10),
        };
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty || change.Property == SizeProperty) Resize();
    }

    /// <summary>The ink. Inherits the text foreground, so a glyph inside a button follows its state.</summary>
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    static Glyph() => AffectsRender<Glyph>(ForegroundProperty, KindProperty);

    /// <summary>A dot; set <see cref="Kind"/> for another icon.</summary>
    public Glyph() : this(GlyphKind.Dot) { }

    /// <summary>An icon of one kind.</summary>
    /// <param name="kind">Which icon.</param>
    /// <param name="size">0 = the natural (almanac) size; otherwise a square box of this size.</param>
    public Glyph(GlyphKind kind, double size = 0)
    {
        // Only what differs from the default: a local value would hide the one a template sets.
        if (size != 0) Size = size;
        if (kind != GlyphKind.Dot) Kind = kind;
        Resize();
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        IsHitTestVisible = false;
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
        => Draw(ctx, Kind, new Rect(Bounds.Size), Foreground ?? NotaPalette.TextStrong);

    /// <summary>Draw <paramref name="kind"/> into <paramref name="r"/> — for custom-drawn views.</summary>
    public static void Draw(DrawingContext ctx, GlyphKind kind, Rect r, IBrush ink)
    {
        double w = r.Width, h = r.Height, x = r.X, y = r.Y, s = Math.Min(w, h);
        double cx = x + w / 2, cy = y + h / 2;
        var pen = new Pen(ink, Math.Max(1.0, s * 1.6 / 24), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        if (Paths.ContainsKey(kind)) { DrawPath(ctx, kind, cx - s / 2, cy - s / 2, s, ink, pen.Thickness); return; }
        switch (kind)
        {
            case GlyphKind.Play:
            {
                // Keep the almanac's 11:14 proportion inside whatever box it is given.
                double ph = Math.Min(h, w * 14 / 11), pw = ph * 11 / 14, px = cx - pw / 2, py = cy - ph / 2;
                Fill(ctx, ink, new Point(px, py), new Point(px + pw, cy), new Point(px, py + ph));
                break;
            }
            case GlyphKind.Stop:
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx - s / 2, cy - s / 2, s, s), 1));
                break;
            case GlyphKind.Record:
                ctx.DrawEllipse(ink, null, new Point(cx, cy), s / 2, s / 2);
                break;
            case GlyphKind.RecordRing:
                ctx.DrawEllipse(null, new Pen(ink, 1.2), new Point(cx, cy), s / 2 - 0.6, s / 2 - 0.6);
                break;
            case GlyphKind.Bypass:
            {
                // A ring with a slash: signal passes by.
                double rr = s * 0.36;
                ctx.DrawEllipse(null, pen, new Point(cx, cy), rr, rr);
                ctx.DrawLine(pen, new Point(cx - rr * 0.7, cy + rr * 0.7), new Point(cx + rr * 0.7, cy - rr * 0.7));
                break;
            }
            case GlyphKind.Plus:
            {
                double d = s * 0.36;
                ctx.DrawLine(pen, new Point(cx - d, cy), new Point(cx + d, cy));
                ctx.DrawLine(pen, new Point(cx, cy - d), new Point(cx, cy + d));
                break;
            }
            case GlyphKind.Minus:
            {
                double d = s * 0.36;
                ctx.DrawLine(pen, new Point(cx - d, cy), new Point(cx + d, cy));
                break;
            }
            case GlyphKind.Grip:
            {
                // Two columns of three dots: a drag handle.
                double dr = Math.Max(0.8, s * 0.09), dx = s * 0.16, dy = s * 0.28;
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j += 2)
                        ctx.DrawEllipse(ink, null, new Point(cx + j * dx, cy + i * dy), dr, dr);
                break;
            }
            case GlyphKind.Headphones:
            {
                // A headband arc over two ear cups.
                double rr = s * 0.36, top = cy + s * 0.06;
                var band = new StreamGeometry();
                using (var c = band.Open())
                {
                    c.BeginFigure(new Point(cx - rr, top), false);
                    c.ArcTo(new Point(cx + rr, top), new Size(rr, rr), 0, false, SweepDirection.Clockwise);
                    c.EndFigure(false);
                }
                ctx.DrawGeometry(null, pen, band);
                double cw = s * 0.2, ch = s * 0.32;
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx - rr - cw * 0.5, top, cw, ch), cw * 0.35));
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx + rr - cw * 0.5, top, cw, ch), cw * 0.35));
                break;
            }
            case GlyphKind.Dot:
                ctx.DrawEllipse(ink, null, new Point(cx, cy), s * 0.3, s * 0.3);
                break;
            case GlyphKind.Close:
            case GlyphKind.Cross:
            {
                double d = s * 0.32;
                ctx.DrawLine(pen, new Point(cx - d, cy - d), new Point(cx + d, cy + d));
                ctx.DrawLine(pen, new Point(cx + d, cy - d), new Point(cx - d, cy + d));
                break;
            }
            case GlyphKind.Check:
                Stroke(ctx, pen, new Point(cx - s * 0.36, cy + s * 0.02), new Point(cx - s * 0.1, cy + s * 0.28), new Point(cx + s * 0.38, cy - s * 0.28));
                break;
            case GlyphKind.ChevronDown:
                Stroke(ctx, pen, new Point(cx - s * 0.3, cy - s * 0.14), new Point(cx, cy + s * 0.16), new Point(cx + s * 0.3, cy - s * 0.14));
                break;
            case GlyphKind.ChevronUp:
                Stroke(ctx, pen, new Point(cx - s * 0.3, cy + s * 0.14), new Point(cx, cy - s * 0.16), new Point(cx + s * 0.3, cy + s * 0.14));
                break;
            case GlyphKind.ChevronRight:
                Stroke(ctx, pen, new Point(cx - s * 0.14, cy - s * 0.3), new Point(cx + s * 0.16, cy), new Point(cx - s * 0.14, cy + s * 0.3));
                break;
            case GlyphKind.ChevronLeft:
                Stroke(ctx, pen, new Point(cx + s * 0.14, cy - s * 0.3), new Point(cx - s * 0.16, cy), new Point(cx + s * 0.14, cy + s * 0.3));
                break;
            case GlyphKind.StepLeft:
                Fill(ctx, ink, new Point(cx + s * 0.28, cy - s * 0.34), new Point(cx - s * 0.3, cy), new Point(cx + s * 0.28, cy + s * 0.34));
                break;
            case GlyphKind.StepRight:
                Fill(ctx, ink, new Point(cx - s * 0.28, cy - s * 0.34), new Point(cx + s * 0.3, cy), new Point(cx - s * 0.28, cy + s * 0.34));
                break;
            case GlyphKind.Edit:
            {
                // A pencil: a slanted shaft and its tip.
                Stroke(ctx, pen, new Point(cx - s * 0.34, cy + s * 0.34), new Point(cx - s * 0.2, cy + s * 0.06), new Point(cx + s * 0.2, cy - s * 0.34),
                    new Point(cx + s * 0.34, cy - s * 0.2), new Point(cx - s * 0.06, cy + s * 0.2), new Point(cx - s * 0.34, cy + s * 0.34));
                break;
            }
            case GlyphKind.Freeze:
            {
                // Three crossing strokes: frozen.
                double d = s * 0.4;
                for (int i = 0; i < 3; i++)
                {
                    double a = Math.PI / 2 + i * Math.PI / 3;
                    ctx.DrawLine(pen, new Point(cx + Math.Cos(a) * d, cy + Math.Sin(a) * d), new Point(cx - Math.Cos(a) * d, cy - Math.Sin(a) * d));
                }
                break;
            }
            case GlyphKind.PopOut:
            {
                double d = s * 0.36;
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - d, cy - d * 0.6, d * 1.4, d * 1.6), 1));
                Stroke(ctx, pen, new Point(cx, cy - d), new Point(cx + d, cy - d), new Point(cx + d, cy));
                ctx.DrawLine(pen, new Point(cx + d, cy - d), new Point(cx + d * 0.1, cy - d * 0.1));
                break;
            }
            case GlyphKind.DockIn:
            {
                // PopOut's frame with the arrow turned around: it points into the frame.
                double d = s * 0.36;
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - d, cy - d * 0.6, d * 1.4, d * 1.6), 1));
                Stroke(ctx, pen, new Point(cx + d * 0.1, cy - d * 0.75), new Point(cx + d * 0.1, cy - d * 0.1), new Point(cx + d * 0.75, cy - d * 0.1));
                ctx.DrawLine(pen, new Point(cx + d, cy - d), new Point(cx + d * 0.1, cy - d * 0.1));
                break;
            }
            case GlyphKind.Cycle:
            {
                double rr = s * 0.34;
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(cx + rr, cy), false);
                    c.ArcTo(new Point(cx, cy - rr), new Size(rr, rr), 0, true, SweepDirection.Clockwise);
                    c.EndFigure(false);
                }
                ctx.DrawGeometry(null, pen, g);
                Stroke(ctx, pen, new Point(cx - s * 0.12, cy - rr - s * 0.14), new Point(cx, cy - rr), new Point(cx - s * 0.12, cy - rr + s * 0.14));
                break;
            }
            case GlyphKind.Copy:
            {
                // A sheet in front of another whose top-left edges peek out.
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - s * 0.12, cy - s * 0.12, s * 0.5, s * 0.5), 1));
                Stroke(ctx, pen, new Point(cx - s * 0.38, cy + s * 0.14), new Point(cx - s * 0.38, cy - s * 0.38), new Point(cx + s * 0.14, cy - s * 0.38));
                break;
            }
            case GlyphKind.Cut:
            {
                // Scissors: two crossing blades over two finger rings.
                double rr = s * 0.13;
                ctx.DrawEllipse(null, pen, new Point(cx - s * 0.24, cy + s * 0.28), rr, rr);
                ctx.DrawEllipse(null, pen, new Point(cx + s * 0.24, cy + s * 0.28), rr, rr);
                ctx.DrawLine(pen, new Point(cx - s * 0.16, cy + s * 0.16), new Point(cx + s * 0.22, cy - s * 0.42));
                ctx.DrawLine(pen, new Point(cx + s * 0.16, cy + s * 0.16), new Point(cx - s * 0.22, cy - s * 0.42));
                break;
            }
            case GlyphKind.Paste:
            {
                // A clipboard: the board and its clip.
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - s * 0.34, cy - s * 0.3, s * 0.68, s * 0.74), 1));
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx - s * 0.2, cy - s * 0.46, s * 0.4, s * 0.28), 1));
                break;
            }
            case GlyphKind.Trash:
            {
                ctx.DrawLine(pen, new Point(cx - s * 0.4, cy - s * 0.24), new Point(cx + s * 0.4, cy - s * 0.24));
                Stroke(ctx, pen, new Point(cx - s * 0.12, cy - s * 0.26), new Point(cx - s * 0.12, cy - s * 0.4), new Point(cx + s * 0.12, cy - s * 0.4), new Point(cx + s * 0.12, cy - s * 0.26));
                Stroke(ctx, pen, new Point(cx - s * 0.28, cy - s * 0.2), new Point(cx - s * 0.22, cy + s * 0.4), new Point(cx + s * 0.22, cy + s * 0.4), new Point(cx + s * 0.28, cy - s * 0.2));
                break;
            }
            case GlyphKind.Duplicate:
            {
                // A clip and its filled twin right after it.
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - s * 0.42, cy - s * 0.22, s * 0.36, s * 0.44), 1));
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx + s * 0.04, cy - s * 0.26, s * 0.42, s * 0.52), 1));
                break;
            }
            case GlyphKind.Split:
            {
                // Two clip halves either side of a cut line.
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx - s * 0.46, cy - s * 0.22, s * 0.3, s * 0.44), 1));
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx + s * 0.16, cy - s * 0.22, s * 0.3, s * 0.44), 1));
                ctx.DrawLine(pen, new Point(cx, cy - s * 0.44), new Point(cx, cy + s * 0.44));
                break;
            }
            case GlyphKind.Consolidate:
            {
                // Converging strokes folding into one block.
                Stroke(ctx, pen, new Point(cx - s * 0.42, cy - s * 0.32), new Point(cx - s * 0.1, cy), new Point(cx - s * 0.42, cy + s * 0.32));
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx + s * 0.04, cy - s * 0.28, s * 0.4, s * 0.56), 1));
                break;
            }
            case GlyphKind.Stems:
            {
                // Consolidate the other way: one block fanning out into three strokes.
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx - s * 0.44, cy - s * 0.28, s * 0.3, s * 0.56), 1));
                var fork = new Point(cx - s * 0.04, cy);
                ctx.DrawLine(pen, fork, new Point(cx + s * 0.44, cy - s * 0.34));
                ctx.DrawLine(pen, fork, new Point(cx + s * 0.44, cy));
                ctx.DrawLine(pen, fork, new Point(cx + s * 0.44, cy + s * 0.34));
                break;
            }
            case GlyphKind.Reverse:
            {
                // ⇄: one arrow each way.
                double y1 = cy - s * 0.2, y2 = cy + s * 0.2, d = s * 0.4, hd = s * 0.15;
                ctx.DrawLine(pen, new Point(cx - d, y1), new Point(cx + d, y1));
                Stroke(ctx, pen, new Point(cx + d - hd, y1 - hd), new Point(cx + d, y1), new Point(cx + d - hd, y1 + hd));
                ctx.DrawLine(pen, new Point(cx + d, y2), new Point(cx - d, y2));
                Stroke(ctx, pen, new Point(cx - d + hd, y2 - hd), new Point(cx - d, y2), new Point(cx - d + hd, y2 + hd));
                break;
            }
            case GlyphKind.Ungroup:
            {
                // Two blocks pulled apart.
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - s * 0.42, cy - s * 0.42, s * 0.36, s * 0.36), 1));
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx + s * 0.06, cy + s * 0.06, s * 0.36, s * 0.36), 1));
                break;
            }
            case GlyphKind.Palette:
            {
                // Three swatches.
                double dr = s * 0.15;
                ctx.DrawEllipse(ink, null, new Point(cx, cy - s * 0.24), dr, dr);
                ctx.DrawEllipse(ink, null, new Point(cx - s * 0.26, cy + s * 0.2), dr, dr);
                ctx.DrawEllipse(ink, null, new Point(cx + s * 0.26, cy + s * 0.2), dr, dr);
                break;
            }
            case GlyphKind.Note:
            {
                // An eighth note: head, stem, flag.
                ctx.DrawEllipse(ink, null, new Point(cx - s * 0.12, cy + s * 0.26), s * 0.18, s * 0.14);
                Stroke(ctx, pen, new Point(cx + s * 0.05, cy + s * 0.24), new Point(cx + s * 0.05, cy - s * 0.42), new Point(cx + s * 0.34, cy - s * 0.2));
                break;
            }
            case GlyphKind.Input:
            {
                // An arrow entering a bracket.
                ctx.DrawLine(pen, new Point(cx - s * 0.44, cy), new Point(cx + s * 0.08, cy));
                Stroke(ctx, pen, new Point(cx - s * 0.1, cy - s * 0.18), new Point(cx + s * 0.08, cy), new Point(cx - s * 0.1, cy + s * 0.18));
                Stroke(ctx, pen, new Point(cx + s * 0.08, cy - s * 0.38), new Point(cx + s * 0.38, cy - s * 0.38), new Point(cx + s * 0.38, cy + s * 0.38), new Point(cx + s * 0.08, cy + s * 0.38));
                break;
            }
            case GlyphKind.Arrow:
            {
                ctx.DrawLine(pen, new Point(cx - s * 0.4, cy), new Point(cx + s * 0.38, cy));
                Stroke(ctx, pen, new Point(cx + s * 0.12, cy - s * 0.26), new Point(cx + s * 0.38, cy), new Point(cx + s * 0.12, cy + s * 0.26));
                break;
            }
            case GlyphKind.Grid:
            {
                // 2×2 slots: the session grid.
                double q = s * 0.34, o = s * 0.04;
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                        ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx + (i == 0 ? -q - o : o), cy + (j == 0 ? -q - o : o), q, q), 1));
                break;
            }
            case GlyphKind.Select:
            {
                // Four corner marks framing a range.
                double d = s * 0.4, l = s * 0.22;
                Stroke(ctx, pen, new Point(cx - d, cy - d + l), new Point(cx - d, cy - d), new Point(cx - d + l, cy - d));
                Stroke(ctx, pen, new Point(cx + d - l, cy - d), new Point(cx + d, cy - d), new Point(cx + d, cy - d + l));
                Stroke(ctx, pen, new Point(cx + d, cy + d - l), new Point(cx + d, cy + d), new Point(cx + d - l, cy + d));
                Stroke(ctx, pen, new Point(cx - d + l, cy + d), new Point(cx - d, cy + d), new Point(cx - d, cy + d - l));
                break;
            }
            case GlyphKind.Save:
            {
                // An arrow dropping into a tray.
                ctx.DrawLine(pen, new Point(cx, cy - s * 0.42), new Point(cx, cy + s * 0.12));
                Stroke(ctx, pen, new Point(cx - s * 0.2, cy - s * 0.08), new Point(cx, cy + s * 0.12), new Point(cx + s * 0.2, cy - s * 0.08));
                Stroke(ctx, pen, new Point(cx - s * 0.4, cy + s * 0.1), new Point(cx - s * 0.4, cy + s * 0.38), new Point(cx + s * 0.4, cy + s * 0.38), new Point(cx + s * 0.4, cy + s * 0.1));
                break;
            }
            case GlyphKind.List:
            {
                for (int i = -1; i <= 1; i++)
                    ctx.DrawLine(pen, new Point(cx - s * 0.38, cy + i * s * 0.3), new Point(cx + s * 0.38, cy + i * s * 0.3));
                break;
            }
            case GlyphKind.Compare:
            {
                // A / B: a square, half filled.
                double d = s * 0.38;
                ctx.DrawRectangle(null, pen, new RoundedRect(new Rect(cx - d, cy - d, d * 2, d * 2), 1));
                ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(cx - d, cy - d, d, d * 2), 1));
                break;
            }
            case GlyphKind.Flatten:
            {
                // A wave above the flat line it becomes.
                Stroke(ctx, pen, new Point(cx - s * 0.42, cy - s * 0.1), new Point(cx - s * 0.21, cy - s * 0.38), new Point(cx, cy - s * 0.1),
                    new Point(cx + s * 0.21, cy - s * 0.38), new Point(cx + s * 0.42, cy - s * 0.1));
                ctx.DrawLine(pen, new Point(cx - s * 0.42, cy + s * 0.3), new Point(cx + s * 0.42, cy + s * 0.3));
                break;
            }
        }
    }

// 24-unit path kinds: (stroke, fill). Stroke parts use the shared pen; fill parts the ink.
    private static readonly Dictionary<GlyphKind, (string? Stroke, string? Fill)> Paths = new Dictionary<GlyphKind, (string? Stroke, string? Fill)>()
    {
        // Clip blocks on three lanes (the Arrangement view), solid.
        [GlyphKind.Arrangement] = (null, "M2.25 3.75 H12 V8.25 H2.25 Z M15 3.75 H21.75 V8.25 H15 Z M6 10.5 H18 V15 H6 Z M2.25 17.25 H9 V21.75 H2.25 Z M12 17.25 H19.5 V21.75 H12 Z"),
        // A grid of clip cells, three tracks by two scenes (the Session view), solid.
        [GlyphKind.Session] = (null, "M2.25 3.75 H7.5 V10.5 H2.25 Z M9.375 3.75 H14.625 V10.5 H9.375 Z M16.5 3.75 H21.75 V10.5 H16.5 Z M2.25 13.5 H7.5 V20.25 H2.25 Z M9.375 13.5 H14.625 V20.25 H9.375 Z M16.5 13.5 H21.75 V20.25 H16.5 Z"),
        // Three nodes joined by cables (the Modular view).
        [GlyphKind.Modular] = ("M2.55 6 A2.7 2.7 0 1 0 7.95 6 A2.7 2.7 0 1 0 2.55 6 Z M2.55 18 A2.7 2.7 0 1 0 7.95 18 A2.7 2.7 0 1 0 2.55 18 Z M16.05 12 A2.7 2.7 0 1 0 21.45 12 A2.7 2.7 0 1 0 16.05 12 Z M7.8 7.2 L16.2 10.8 M7.8 16.8 L16.2 13.2", null),
        // A piano keyboard: case, key dividers, three black keys.
        [GlyphKind.Keyboard] = ("M3.5 6 h17 v12 h-17 zM9.2 6 v12 M14.801 6 v12 M6.3 6 v5 M12 6 v5 M17.7 6 v5", null),
        // Three faders with offset handles (audio effects).
        [GlyphKind.Sliders] = ("M7 4.5 v15 M12 4.5 v15 M17 4.5 v15 M5 9 h4 M10 14.5 h4 M15 7.5 h4", null),
        // An arrow down onto a line.
        [GlyphKind.Downloads] = ("M12 4 V15 M7 10 L12 15 L17 10 M5 19 H19", null),
        // A five-point star, outlined.
        [GlyphKind.Star] = ("M12 3 L14.5 9 L21 9.3 L16 13.5 L17.7 20 L12 16.2 L6.3 20 L8 13.5 L3 9.3 L9.5 9 Z", null),
        // A five-point star, solid (a favourite).
        [GlyphKind.StarFilled] = (null, "M12 3 L14.5 9 L21 9.3 L16 13.5 L17.7 20 L12 16.2 L6.3 20 L8 13.5 L3 9.3 L9.5 9 Z"),
        // A bookmark (a saved preset).
        // A folder with its tab (Files, groups, "show in Finder"): drawn on the shared grid with
        // the rail's padding, so it is no bigger than its neighbours (#579).
        [GlyphKind.Folder] = ("M4 7 a1.5 1.5 0 0 1 1.5 -1.5 h4.2 l2 2 h6.8 a1.5 1.5 0 0 1 1.5 1.5 v8 a1.5 1.5 0 0 1 -1.5 1.5 h-13 a1.5 1.5 0 0 1 -1.5 -1.5 z", null),
        // The Files browse view (spec 092): home, a drive, an audio file's waveform.
        [GlyphKind.Home] = ("M4 11.2 L12 4.5 L20 11.2 M6.5 9.4 V19.5 H17.5 V9.4 M10 19.5 V14.5 H14 V19.5", null),
        [GlyphKind.Drive] = ("M3.5 13.5 h17 v5 a1 1 0 0 1 -1 1 h-15 a1 1 0 0 1 -1 -1 z M3.5 13.5 l2.6 -7.4 a1 1 0 0 1 0.95 -0.7 h9.9 a1 1 0 0 1 0.95 0.7 l2.6 7.4 M16 16.5 h1.5", null),
        [GlyphKind.AudioFile] = ("M4 12 h1 M7.5 9 v6 M10.5 5.5 v13 M13.5 8.5 v7 M16.5 6.5 v11 M19.5 10 v4", null),
        [GlyphKind.Bookmark] = ("M6.5 4 h11 v16 l-5.5 -4.399 l-5.5 4.399 z", null),
        // A document with a dog-ear and two lines (a project).
        [GlyphKind.Doc] = ("M6 3.5 h7.601 l4.8 4.8 v12.199 h-12.4 zM13.601 3.5 v4.8 h4.8 M9.2 13.399 h6 M9.2 16.8 h6", null),
        // An eighth note (MIDI effects).
        [GlyphKind.Midi] = ("M6 17.201 a2.599 2.4 0 1 0 5.2 0 a2.599 2.4 0 1 0 -5.2 0 M11.2 17.201 V5 c3 0.9 5.599 2.4 5.599 5.599", null),
        // Two nodes joined by a link (a MIDI-learn mapping).
        [GlyphKind.Map] = ("M3.401 17.599 a2.599 2.599 0 1 0 5.2 0 a2.599 2.599 0 1 0 -5.2 0 M15.4 6.401 a2.599 2.599 0 1 0 5.2 0 a2.599 2.599 0 1 0 -5.2 0 M7.901 15.701 L16.099 8.3", null),
        // A clock with a counter-clockwise tail (version history).
        [GlyphKind.History] = ("M4.601 9.2 A8 8 0 1 1 4 12 M4.601 9.2 L3.6 5.8 M4.601 9.2 L8 8.599 M12 7.601 V12 L15 14", null),
        // A window with its side panel filled on the left / on the right (specs/125).
        [GlyphKind.PanelLeft] = ("M3.5 5.5 h17 v13 h-17 zM9.5 5.5 v13", "M3.5 5.5 H9.5 V18.5 H3.5 Z"),
        [GlyphKind.PanelRight] = ("M3.5 5.5 h17 v13 h-17 zM14.5 5.5 v13", "M14.5 5.5 H20.5 V18.5 H14.5 Z"),
        // A window with its bottom panel filled (Settings › Layout, specs/138).
        [GlyphKind.LayoutPanels] = ("M3.5 5.5 h17 v13 h-17 zM3.5 13.5 h17", "M3.5 13.5 H20.5 V18.5 H3.5 Z"),
        // A clip with the band its name sits in.
        [GlyphKind.SectionClip] = ("M4 6.5 H20 V17.5 H4 Z M4 10 H20", null),
        // Three note bars, as in the piano roll.
        [GlyphKind.SectionNotes] = (null, "M4 5.5 H11.5 V8.5 H4 Z M9 10.5 H19 V13.5 H9 Z M6 15.5 H14.5 V18.5 H6 Z"),
        // Three white keys and two black ones.
        [GlyphKind.SectionScale] = ("M4 5 H20 V19 H4 Z M9.33 13 V19 M14.67 13 V19", "M7.8 5 H10.8 V13 H7.8 Z M13.2 5 H16.2 V13 H13.2 Z"),
        [GlyphKind.FitNotes] = ("M2 5 V19 M22 5 V19 M6 12 H18 M9 9 L6 12 L9 15 M15 9 L18 12 L15 15", null),
        [GlyphKind.FoldNotes] = ("M5 12 H19 M8 3 L12 7 L16 3 M8 21 L12 17 L16 21", null),
        // Velocity bars on a floor line: the lane area under the notes (#1231).
        [GlyphKind.Lanes] = ("M3.5 19.5 H20.5 M7 19.5 V12 M11 19.5 V6.5 M15 19.5 V14 M18.5 19.5 V9.5", null),
        // A screen on its stand.
        [GlyphKind.SectionDisplay] = ("M4 5 H20 V16 H4 Z M9 20 H15 M12 16 V20", null),
        // A four-point spark.
        [GlyphKind.SectionGenerate] = ("M12 3.5 L13.7 10.3 L20.5 12 L13.7 13.7 L12 20.5 L10.3 13.7 L3.5 12 L10.3 10.3 Z", null),
        // Play inside a ring.
        [GlyphKind.SectionPlayback] = ("M12 3.5 A8.5 8.5 0 1 0 12 20.5 A8.5 8.5 0 1 0 12 3.5 Z", "M10 8.5 L15.5 12 L10 15.5 Z"),
        [GlyphKind.SectionPoints] = ("M3 17.5 H9 L14.5 7.5 H21", "M7.1 17.5 a1.9 1.9 0 1 0 3.8 0 a1.9 1.9 0 1 0 -3.8 0 M12.6 7.5 a1.9 1.9 0 1 0 3.8 0 a1.9 1.9 0 1 0 -3.8 0"),
        [GlyphKind.SectionTransform] = ("M5 7 V17 H19 V7 Z M3 5 h4 v4 h-4 z M17 5 h4 v4 h-4 z M3 15 h4 v4 h-4 z M17 15 h4 v4 h-4 z", null),
        [GlyphKind.SectionShapes] = ("M3 12 C5.5 3 8.5 3 12 12 S18.5 21 21 12", null),
        [GlyphKind.ShapeRamp] = ("M3 17 L21 7", null), [GlyphKind.ShapeTriangle] = ("M3 17 L12 7 L21 17", null),
        [GlyphKind.SectionCleanUp] = ("M3 9 L6 5 L9 10 L12 5 L15 10 L18 5 L21 9 M3 18 C9 13 15 13 21 18", null),
        [GlyphKind.ShapeSine] = ("M3 17 C8 17 7 7 12 7 S16 17 21 17", null), [GlyphKind.ShapeSquare] = ("M3 17 V7 H12 V17 H21 V7", null),
        [GlyphKind.ShapeAdsr] = ("M3 17 L7 7 L11 12 H16 L21 17", null),
        // A wave held between two warp markers.
        [GlyphKind.SectionWarp] = ("M3 12 C5 7 7 17 9.5 12 S14 7 16 12 S19 17 21 12 M7 4 V20 M17 4 V20", null),
        // The arrow pointer (the Select tool).
        [GlyphKind.Pointer] = ("M6.5 3.5 V18 L10.2 14.6 L12.8 20.3 L15.2 19.2 L12.7 13.6 H17.8 Z", null),
        // A pencil, point down-left, with the line of its ferrule (the Draw tool).
        [GlyphKind.Pencil] = ("M15.5 4.5 L19.5 8.5 L8.5 19.5 L4 20 L4.5 15.5 Z M13 7 L17 11", null),
        // An eraser on its stroke (the Erase tool).
        [GlyphKind.Eraser] = ("M14 4.5 L20 10.5 L11 19.5 H7.5 L3.5 15.5 Z M8.5 9.5 L14.5 15.5 M11 19.5 H20.5", null),
        // A brush, bristles down-left, over a row of three dabs (the Paint tool).
        [GlyphKind.Brush] = ("M20 4 L12.5 11.5 M12.5 11.5 L10 9 L7 12 L9.5 14.5 Z M3.5 20 H6 M9 20 H11.5 M14.5 20 H17", null),
        // A rising line between two end points (the Line tool).
        [GlyphKind.LineTool] = ("M6.5 17.5 L17.5 6.5 M4 17.5 a2.5 2.5 0 1 0 5 0 a2.5 2.5 0 1 0 -5 0 M15 6.5 a2.5 2.5 0 1 0 5 0 a2.5 2.5 0 1 0 -5 0", null),
        // A note bar struck through (the Mute tool).
        [GlyphKind.MuteNote] = ("M3.5 9.5 H20.5 V14.5 H3.5 Z M5 19.5 L19 4.5", null),
        // A window with its left sidebar ruled off.
        [GlyphKind.Sidebar] = ("M3.5 5.5 h17 v13 h-17 zM9.5 5.5 v13", null),
        // Three centred rules, shortening downward (view options).
        [GlyphKind.Options] = ("M4 7 H20 M7 12 H17 M10 17 H14", null),
        // Three equal rules: the application menu (#518).
        [GlyphKind.Menu] = ("M4 6.5 H20 M4 12 H20 M4 17.5 H20", null),
        // Three dots in a row: more of the bar, in a menu (#520).
        [GlyphKind.More] = (null, "M5 10.25 A1.75 1.75 0 1 0 5 13.75 A1.75 1.75 0 1 0 5 10.25 Z M12 10.25 A1.75 1.75 0 1 0 12 13.75 A1.75 1.75 0 1 0 12 10.25 Z M19 10.25 A1.75 1.75 0 1 0 19 13.75 A1.75 1.75 0 1 0 19 10.25 Z"),
        // A magnifier.
        [GlyphKind.Search] = ("M10.5 4 A6.5 6.5 0 1 0 10.5 17 A6.5 6.5 0 1 0 10.5 4 M15.5 15.5 L21 21", null),
        // A small solid triangle pointing right (a closed disclosure).
        [GlyphKind.CaretRight] = (null, "M8.25 4.5 L17.25 12 L8.25 19.5 Z"),
        // A small solid triangle pointing down (an open disclosure).
        [GlyphKind.CaretDown] = (null, "M4.5 8.25 L19.5 8.25 L12 17.25 Z"),
        // Level bars of different heights (audio).
        [GlyphKind.Levels] = ("M4 10 V14 M8 7 V17 M12 4 V20 M16 8 V16 M20 11 V13", null),
        // A game controller.
        [GlyphKind.Gamepad] = ("M7 8 H17 A4 4 0 0 1 21 12 V13 A4 4 0 0 1 14 16 H10 A4 4 0 0 1 3 13 V12 A4 4 0 0 1 7 8 ZM7 11 V13 M6 12 H8 M16 11.5 H16.009 M18 12.5 H18.011", null),
        // A phone (Remote).
        [GlyphKind.Phone] = ("M8 3 H16 A1.5 1.5 0 0 1 17.5 4.5 V19.5 A1.5 1.5 0 0 1 16 21 H8 A1.5 1.5 0 0 1 6.5 19.5 V4.5 A1.5 1.5 0 0 1 8 3 ZM11 18 H13", null),
        // A plug with two prongs (plug-ins).
        [GlyphKind.Plug] = ("M9 3 V7 M15 3 V7 M6 7 H18 V11 A6 6 0 0 1 6 11 ZM12 17 V21", null),
        // A folder with rounded corners (the content library).
        [GlyphKind.Library] = ("M3 7 A1.001 1.001 0 0 1 4 6 H9 L11 8 H20 A1.001 1.001 0 0 1 21 9 V18 A1.001 1.001 0 0 1 20 19 H4 A1.001 1.001 0 0 1 3 18 Z", null),
        // A half-filled circle (appearance).
        [GlyphKind.Appearance] = ("M12 4 A8 8 0 1 0 12 20 ZM12 4 A8 8 0 0 1 12 20", null),
        // A keycap row on a keyboard (shortcuts).
        [GlyphKind.Shortcuts] = ("M3 7 H21 V17 H3 ZM7 11 H7.01 M11 11 H11.01 M15 11 H15.011 M8 14 H16", null),
        // Three quarters of a ring, open at the top right (an Assistant tool call running).
        [GlyphKind.Spinner] = ("M19.5 12 A7.5 7.5 0 1 1 12 4.5", null),
        // An arrow pointing up (send a message).
        [GlyphKind.Send] = ("M12 19 V5 M6 11 L12 5 L18 11", null),
        // A circular arrow (a new version: Settings → Updates).
        [GlyphKind.Update] = ("M19.5 12 A7.5 7.5 0 1 1 17.304 6.696 M17.4 2.4 V6.75 H13.05", null),
        // A controller with keys (MIDI devices).
        [GlyphKind.MidiPort] = ("M4 5 H20 V19 H4 ZM8 5 V13 M12 5 V13 M16 5 V13", null),
        // A prompt: chevron and cursor (a command).
        [GlyphKind.Action] = ("M5 7 L10 12 L5 17 M12 17 H19", null),
        // Three rules, the last short (a track).
        [GlyphKind.Track] = ("M4 7 H20 M4 12 H20 M4 17 H13", null),
        [GlyphKind.MeterTrack] = ("M4 6 H20 M4 18 H20 M7 6 V18 M12 6 V14 M16 6 V14", null),
        // A box with a knob (a device).
        [GlyphKind.Device] = ("M4 5 H20 V19 H4 ZM9 12 A3 3 0 1 0 15 12 A3 3 0 1 0 9 12", null),
        // A bookmark (a preset).
        [GlyphKind.Preset] = ("M7 4 H17 V20 L12 16 L7 20 Z", null),
        // Two nodes joined by a cable (a modular patch).
        // Two jacks and the cable sagging between them: the browser's Modular tab (spec 095).
        [GlyphKind.PatchCable] = ("M2.5 7 A2.5 2.5 0 1 0 7.5 7 A2.5 2.5 0 1 0 2.5 7 Z M16.5 7 A2.5 2.5 0 1 0 21.5 7 A2.5 2.5 0 1 0 16.5 7 Z M5 9.5 C5 21 19 21 19 9.5", null),
        [GlyphKind.Patch] = ("M4 7 A2.501 2.501 0 1 0 9 7 A2.501 2.501 0 1 0 4 7 M15 17 A2.501 2.501 0 1 0 20 17 A2.501 2.501 0 1 0 15 17 M8.5 8.5 L15.5 15.5", null),
        // Two arrows chasing each other (loop).
        [GlyphKind.Undo] = ("M8 5 L4 9 L8 13 M4 9 H14 A5 5 0 0 1 14 19 H9", null),
        [GlyphKind.Redo] = ("M16 5 L20 9 L16 13 M20 9 H10 A5 5 0 0 0 10 19 H15", null),
        [GlyphKind.Loop] = ("M17 3 l3 3 l-3 3 M20 6 H8 a4 4 0 0 0 -4 4 v1.001 M7 21 l-3 -3 l3 -3 M4 18 h12 a4 4 0 0 0 4 -4 v-1.001", null),
        // Two stacked layers (loop recording that adds every pass).
        [GlyphKind.Overdub] = ("M4 10 H14 V20 H4 Z M9 10 V5 H20 V15 H14", null),
        // One layer, a turn arrow over it (loop recording that keeps the latest pass).
        [GlyphKind.Replace] = ("M4 10 H14 V20 H4 Z M9 7 A6 6 0 0 1 20 9.5 V14 M17.5 11.5 L20 14 L22.5 11.5", null),
        // A speaker cone; layer a Speaker* wave kind over it.
        [GlyphKind.Speaker] = ("M4 9 h4 l5 -4 v14 l-5 -4 h-4 z", null),
        // A speaker with one wave (Settings → Outputs).
        [GlyphKind.Output] = ("M4 9 h4 l5 -4 v14 l-5 -4 h-4 z M16 9.5 a3.5 3.5 0 0 1 0 5 M18.5 7 a7 7 0 0 1 0 10", null),
        // The power mark: a stem in an open ring (a deactivated track).
        [GlyphKind.Power] = ("M12 3 v8 M6.8 6.8 a8 8 0 1 0 10.4 0", null),
        // A shield (a solo-safe track).
        [GlyphKind.Shield] = ("M12 3 L19 6 V11 C19 16 16 19 12 21 C8 19 5 16 5 11 V6 Z", null),
        // A globe: its outline, the equator and one meridian (Settings → Language).
        [GlyphKind.Globe] = ("M12 3 A9 9 0 1 0 12 21 A9 9 0 1 0 12 3 Z M3 12 H21 M12 3 A13.5 13.5 0 0 1 12 21 A13.5 13.5 0 0 1 12 3", null),
        // A cross beside the speaker (muted).
        [GlyphKind.SpeakerMute] = ("M16 9 l5 6 M21 9 l-5 6", null),
        // One wave beside the speaker (quiet).
        [GlyphKind.SpeakerLow] = ("M16 9.5 a3.5 3.5 0 0 1 0 5", null),
        // Two waves beside the speaker (loud).
        [GlyphKind.SpeakerHigh] = ("M16 9.5 a3.5 3.5 0 0 1 0 5 M18.5 7 a7 7 0 0 1 0 10", null),
        // A metronome: body, rod and weight.
        [GlyphKind.Metronome] = ("M9.8 5.5 H14.201 L19 20 H5 ZM12 19 L13.9 3.2", "M11.329 11 A1.6 1.6 0 1 0 14.53 11 A1.6 1.6 0 1 0 11.329 11 Z"),
        // A playhead with a short arrow pointing right (follow playhead: the view keeps up with it).
        [GlyphKind.Follow] = ("M7 7.5 V20 M12 13.5 H20 M17 10.5 L20 13.5 L17 16.5", "M4.5 4 H9.5 L7 7.5 Z"),
        // A horseshoe magnet with banded poles (snap to grid).
        [GlyphKind.Snap] = (null, "M4 17 V12.5 A8 8 0 0 1 20 12.5 V17 H15.5 V12.5 A3.5 3.5 0 0 0 8.5 12.5 V17 ZM4 19 H8.5 V21.5 H4 ZM15.5 19 H20 V21.5 H15.5 Z"),
        // A breakpoint envelope with two handles.
        [GlyphKind.Automation] = ("M3 17.5 H9 L14.5 7.5 H21", "M7.099 17.5 A1.9 1.9 0 1 0 10.901 17.5 A1.9 1.9 0 1 0 7.099 17.5 ZM12.6 7.5 A1.9 1.9 0 1 0 16.399 7.5 A1.9 1.9 0 1 0 12.6 7.5 Z"),
        // Three channel faders, each a slot with a solid cap at its own level (the Mixer).
        [GlyphKind.Mixer] = ("M6 4 V20 M12 4 V20 M18 4 V20", "M4 12.5 H8 V16 H4 ZM10 6.5 H14 V10 H10 ZM16 10 H20 V13.5 H16 Z"),
        [GlyphKind.Assistant] = ("M5.5 4 H18.5 A1.5 1.5 0 0 1 20 5.5 V15 A1.5 1.5 0 0 1 18.5 16.5 H10.5 L6.5 20 V16.5 H5.5 A1.5 1.5 0 0 1 4 15 V5.5 A1.5 1.5 0 0 1 5.5 4 Z M9.9 8.3 A2.15 2.15 0 1 1 12.9 10.2 C12.3 10.6 12 11 12 11.7", "M11.1 13.9 A0.9 0.9 0 1 0 12.9 13.9 A0.9 0.9 0 1 0 11.1 13.9 Z"),
        // The OS marks share a height and a centre: they stand side by side in Downloads.
        // The Apple mark.
        [GlyphKind.Apple] = (null, "F1 M12.098 7.426 C9.737 5.852 4.721 6.05 4.721 11.951 C4.721 16.673 7.573 21 9.442 21 C10.722 21 11.114 20.311 12.098 20.311 C13.082 20.311 13.475 21 14.754 21 C16.229 21 18.394 18.245 19.279 15.492 C17.606 14.803 16.623 13.328 16.623 11.656 C16.623 10.082 17.508 8.803 18.786 8.115 C17.213 6.246 14.065 6.147 12.098 7.426 ZM12.294 6.541 C12.294 4.574 13.672 3.099 15.639 3 C15.639 4.967 14.263 6.442 12.294 6.541 Z"),
        // The Windows mark.
        [GlyphKind.Windows] = (null, "M3.5 3.5 H11 V11 H3.5 ZM13 3.5 H20.5 V11 H13 ZM3.5 13 H11 V20.5 H3.5 ZM13 13 H20.5 V20.5 H13 Z"),
        // The Linux penguin (even-odd, so the belly is a hole).
        [GlyphKind.Linux] = (null, "F1 M12 3 C13.894 3 15.031 4.516 15.031 6.601 C15.031 8.116 14.369 8.874 14.842 10.011 C16.358 12.094 18.632 14.748 18.063 17.969 L19.389 21 H4.611 L5.937 17.969 C5.368 14.748 7.642 12.094 9.158 10.011 C9.631 8.874 8.969 8.116 8.969 6.601 C8.969 4.516 10.106 3 12 3 ZM12 10.769 C10.2 10.769 8.969 13.422 8.969 16.073 C8.969 18.442 10.295 19.863 12 19.863 C13.705 19.863 15.031 18.442 15.031 16.073 C15.031 13.422 13.8 10.769 12 10.769 Z"),
        // Two interlocked chain links (a live-freeze link).
        // A padlock, shut and open: a clip locked as reference in the multi-clip editor (specs/029).
        [GlyphKind.Lock] = ("M5 11 h14 v10 h-14 z M8 11 v-3 a4 4 0 0 1 8 0 v3", null),
        [GlyphKind.LockOpen] = ("M5 11 h14 v10 h-14 z M8 11 v-3 a4 4 0 0 1 7.8 -1.2", null),
        [GlyphKind.Flask] = ("M9 3 h6 M10 3 v6 l-5.5 10 a1.5 1.5 0 0 0 1.3 2 h12.4 a1.5 1.5 0 0 0 1.3 -2 l-5.5 -10 v-6 M7.5 15 h9", null),
        [GlyphKind.Eye] = ("M2 12 Q7 5 12 5 Q17 5 22 12 Q17 19 12 19 Q7 19 2 12 Z M15 12 A3 3 0 1 1 9 12 A3 3 0 1 1 15 12", null),
        [GlyphKind.EyeOff] = ("M4 4 L20 20 M9 6 Q16 3 22 12 Q20 15 18 16 M6 8 Q4 9 2 12 Q7 19 12 19 Q14 19 16 18", null),
        // Two arrows out to opposite corners (fill the window), and the same arrows turned in.
        [GlyphKind.Expand] = ("M14 4 H20 V10 M20 4 L14 10 M10 20 H4 V14 M4 20 L10 14", null),
        [GlyphKind.Shrink] = ("M20 4 L14 10 M14 5 V10 H19 M4 20 L10 14 M5 14 H10 V19", null),
        // A row turning into a column (specs/108): a bar across the top, a bar down the left, an arc between.
        [GlyphKind.TurnGrid] = ("M3.5 3.5 h17 v4 h-17 z M3.5 11 v9.5 h4 v-9.5 z M12 12 A6 6 0 0 1 18 18 M15.5 16.5 L18 19 L20.5 16.5", null),
        [GlyphKind.Ara] = ("M4 15 h4 M10 9 h5 M17 5 h3 M8 15 L10 9 M15 9 L17 5", null),
        [GlyphKind.ChainLink] = ("M4.066 8.428 L9.399 13.763 A3.085 3.085 0 0 0 13.763 9.399 L8.428 4.066 A3.085 3.085 0 0 0 4.066 8.428 ZM10.238 14.601 L15.572 19.933 A3.085 3.085 0 0 0 19.933 15.572 L14.601 10.238 A3.085 3.085 0 0 0 10.238 14.601 Z", null),
    }.With(CardGlyphs.Paths);

    private static readonly Dictionary<GlyphKind, (Geometry? Stroke, Geometry? Fill)> Parsed = new();

    // A path kind in the s×s box at (x, y): the 24-unit grid scaled as a whole, the stroke
    // kept at the shared on-screen weight.
    internal static void DrawPath(DrawingContext ctx, GlyphKind kind, double x, double y, double s, IBrush ink, double strokePx)
    {
        if (!Parsed.TryGetValue(kind, out var g))
        {
            var (st, fi) = Paths[kind];
            Parsed[kind] = g = (st is null ? null : Geometry.Parse(st), fi is null ? null : Geometry.Parse(fi));
        }
        double k = s / 24;
        using (ctx.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(x, y)))
        {
            if (g.Fill is not null) ctx.DrawGeometry(ink, null, g.Fill);
            if (g.Stroke is not null)
                ctx.DrawGeometry(null, new Pen(ink, strokePx / k, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), g.Stroke);
        }
    }

    private static void Fill(DrawingContext ctx, IBrush ink, params Point[] pts) => ctx.DrawGeometry(ink, null, Figure(pts, closed: true));

    private static void Stroke(DrawingContext ctx, IPen pen, params Point[] pts) => ctx.DrawGeometry(null, pen, Figure(pts, closed: false));

    private static StreamGeometry Figure(Point[] pts, bool closed)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], closed);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(closed);
        return g;
    }

    /// <summary>An existing caption followed by a drawn chevron whose ink follows the text's
    /// foreground — for dropdown captions that used to end in a typed "▾".</summary>
    public static StackPanel WithChevron(TextBlock text, double glyphSize = 8)
    {
        var chev = new Glyph(GlyphKind.ChevronDown, glyphSize);
        chev.Bind(ForegroundProperty, text.GetObservable(TextBlock.ForegroundProperty));
        return new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 5,
            HorizontalAlignment = text.HorizontalAlignment, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Children = { text, chev },
        };
    }

    /// <summary>A label followed by a glyph (a "Volume ▾" style dropdown caption).</summary>
    public static StackPanel Labeled(string text, GlyphKind kind, double fontSize = 11, double glyphSize = 8, double spacing = 5)
        => new()
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = spacing,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Children = { new TextBlock { Text = text, FontSize = fontSize, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, new Glyph(kind, glyphSize) },
        };
}

/// <summary>The card editor's palette icons (specs/127), kept apart from <see cref="Glyph"/> so it
/// stays in its size; drawn like every other path kind.</summary>
internal static class CardGlyphs
{
    internal static readonly Dictionary<GlyphKind, (string? Stroke, string? Fill)> Paths = new()
    {
        [GlyphKind.CardKnob] = ("M5 12 a7 7 0 1 0 14 0 a7 7 0 1 0 -14 0 M12 12 L15.5 8.5", null),
        [GlyphKind.CardBar] = ("M3.5 10 H20.5 V14 H3.5 Z M13.5 7.5 V16.5", null),
        [GlyphKind.CardSwitch] = ("M3.5 7.5 H20.5 V16.5 H3.5 Z", "M13.5 9.5 H18.5 V14.5 H13.5 Z"),
        [GlyphKind.CardSegments] = ("M3.5 8 H20.5 V16 H3.5 Z M9.2 8 V16 M14.8 8 V16", null),
        [GlyphKind.CardMenu] = ("M3.5 7.5 H20.5 V16.5 H3.5 Z M13.5 11 L15.5 13 L17.5 11", null),
        [GlyphKind.CardNumber] = ("M3.5 7.5 H20.5 V16.5 H3.5 Z M7.5 10.5 L9 9.8 V14.2 M12 10.2 H15 L12 14.2 H15.5", null),
        [GlyphKind.CardLabel] = ("M6 6 H18 M12 6 V18", null),
        [GlyphKind.CardSection] = ("M3.5 5.5 H20.5 V18.5 H3.5 Z M6.5 9 H11", null),
        [GlyphKind.CardMeter] = ("M9 4 H15 V20 H9 Z", "M9 12 H15 V20 H9 Z"),
        [GlyphKind.CardScope] = ("M3.5 5.5 H20.5 V18.5 H3.5 Z M5.5 12 C7.5 7.5 9.5 7.5 12 12 S16.5 16.5 18.5 12", null),
    };

    internal static Dictionary<GlyphKind, (string? Stroke, string? Fill)> With(this Dictionary<GlyphKind, (string? Stroke, string? Fill)> paths,
        Dictionary<GlyphKind, (string? Stroke, string? Fill)> more)
    {
        foreach (var (k, v) in more) paths[k] = v;
        return paths;
    }
}

// The editing cursors (specs/151), drawn by CursorGlyphs.
internal enum EditIcon
{
    Pencil, Eraser, Brush, Line, Scissors, Loop, Stretch, Ratchet, Mute, Curve, Grab, Grabbing, ZoomIn, ZoomOut
}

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
