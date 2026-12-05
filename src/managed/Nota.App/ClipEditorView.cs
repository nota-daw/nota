// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Clip for MIDI clips (style guide): a 38px header — the clip cell, Notes |
// Envelopes and the help hint, then the Scale switch with its key, mode and "Remove out of
// scale", and the Tools toggle — over the settings strip (ClipPropsView), then the piano roll
// (PianoRollView) with the 272px clip-tools panel (MidiToolsView) beside it, one column or
// two (specs/055). Envelopes is a mode of the same canvas: the
// notes dim under a wash and the clip envelope (Velocity / Volume) is drawn over them in
// brass, on the roll's own beat axis so zoom and scroll carry over. With several clips open
// (specs/029) the header, inspector and envelopes follow the roll's active clip.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using static Nota.App.ClipEditorKit;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ClipEditorView : UserControl
{
    public PianoRollView Roll { get; }

    private EnvOverlay? _envOverlay;
    private readonly IAudioEngine? _engine;
    private readonly TextBlock _nameText;
    private readonly Border _colorBar;
    private readonly ClipPropsView _props;
    private readonly MidiToolsView _tools;
    private readonly ToggleButton _toolsToggle;
    private readonly ToggleButton _devicesToggle;
    private Action<int> _setTab = _ => { };
    private bool _envMode;

    public ClipEditorView(PianoRollView roll, string clipName, double startBeat,
                          IAudioEngine? engine = null, int trackId = -1, int clipIndex = -1, double lengthBeats = 4,
                          Action<bool>? setTrackMode = null)
    {
        Roll = roll;
        _engine = engine;
        if (engine is not null && trackId > 0 && clipIndex >= 0)
        {
            _envOverlay = new EnvOverlay(roll, engine, trackId, clipIndex, lengthBeats);
            clipName = ClipName(trackId, clipIndex, clipName);
        }

        // Settings strip over roll | clip-tools panel. The tools panel is a toggle rather than
        // a tab because its whole point is watching the roll change while you turn a knob.
        // Docked, the tools panel picks its columns from the width and the roll takes the
        // rest (specs/055).
        _props = new ClipPropsView(roll, startBeat, ModeControl(roll, setTrackMode));
        _tools = new MidiToolsView(roll) { IsVisible = false };
        DockPanel.SetDock(_tools, Dock.Right);
        var body = new DockPanel { Children = { _tools, roll } };

        _toolsToggle = new ToggleButton { Content = Loc.T("clip_editor.tools"), Padding = new Thickness(12, 0), Classes = { "chip", "flat" } };
        _toolsToggle.Click += (_, _) => SetTools(_toolsToggle.IsChecked == true);

        var tabs = Segments(new[] { Loc.T("clip_editor.notes"), Loc.T("clip_editor.envelopes") }, 0, i => ShowTab(i == 1), out _setTab);
        if (_envOverlay is null) Inactive.Set(tabs, true);   // session slots carry no clip envelope
        _devicesToggle = new ToggleButton
        {
            Content = Loc.T("main.devices"), Padding = new Thickness(8, 0),
            Classes = { "chip", "flat" }, IsVisible = false,
        };
        ToolTip.SetTip(_devicesToggle, Loc.T("clip_editor.detached_devices_tip"));
        _devicesToggle.Click += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is DetailWindow window)
                window.SetDevicesVisible(_devicesToggle.IsChecked == true);
        };
        var modes = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { tabs, _devicesToggle },
        };
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { AuditionControl(), NoteColourControl(), FitControl(roll), SnapControl(roll), HeaderDivider(), ScaleControls(), HeaderDivider(), _toolsToggle },
        };
        // The gesture hint fills the header's free space: one line when there is room, two in
        // a narrower editor (the header holds two caption lines), trimmed only past that, and
        // always readable in full in its tooltip.
        string hintText = Loc.T("clip_props.note_grid_edit_hint");
        var hint = Hint(hintText);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.MaxLines = 2;
        hint.Background = Brushes.Transparent;   // hit-testable across its box, for the tooltip
        hint.TextTrimming = TextTrimming.WordEllipsis;
        hint.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(hint, hintText);
        var header = Header(roll.TrackBrush, HeaderName(clipName), "MIDI", modes, hint, right, double.NaN, out _nameText, out _colorBar);
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_props, Dock.Top);
        Content = new DockPanel { Background = NotaPalette.Gutter, Children = { header, _props, body } };
        roll.ActiveClipChanged += OnActiveClipChanged;
        if (roll.Clips.IsMulti) OnActiveClipChanged();   // envelopes on the active clip's place on the axis
    }

    internal void SetDetachedDevicesState(bool? visible)
    {
        _devicesToggle.IsChecked = visible == true;
        _devicesToggle.IsVisible = visible.HasValue;
    }

    private string ClipName(int trackId, int clipIndex, string fallback)
    {
        if (Roll.ClipNameOf?.Invoke(trackId, clipIndex) is { } label) return label;
        var named = _engine?.GetClipName(trackId, clipIndex);
        return string.IsNullOrWhiteSpace(named) ? fallback : named;
    }

    private void RefreshClipName()
    {
        var clip = Roll.ActiveClip;
        if (clip.TrackId > 0)
            _nameText.Text = HeaderName(ClipName(clip.TrackId, clip.ClipIndex, Loc.F("clip_editor.track_clip", clip.TrackId)));
    }

    // "Bass 2 · +2 clips" while several clips are open.
    private string HeaderName(string name)
        => Roll.Clips.Count > 1 ? $"{name} · +{Roll.Clips.Count - 1} {(Roll.Clips.Count == 2 ? "clip" : "clips")}" : name;

    // Clip | Track (specs/059), at the top of the inspector: one clip, or every MIDI clip of its
    // track on the arrangement's timeline. The host rebuilds the editor on a switch. Arrangement
    // clips only.
    private static Control? ModeControl(PianoRollView roll, Action<bool>? setTrackMode)
    {
        if (setTrackMode is null) return null;
        var seg = Segments(new[] { Loc.T("common.clip"), Loc.T("common.track") }, roll.Clips.TrackMode ? 1 : 0, i => setTrackMode(i == 1), out _, fill: true);
        ToolTip.SetTip(seg, Loc.T("clip_editor.clip_the_selected_clip_track"));
        return seg;
    }

    // Another clip became active: name, colour, start and the envelope target follow it.
    private void OnActiveClipChanged()
    {
        if (_engine is null) return;
        var a = Roll.ActiveClip;
        if (a.TrackId <= 0) return;
        RefreshClipName();
        _colorBar.Background = Roll.TrackBrush;
        _props.SetStart(a.StartBeat);
        _envOverlay = new EnvOverlay(Roll, _engine, a.TrackId, a.ClipIndex, a.LengthBeats)
        {
            Offset = Roll.Clips.EditorStart(Roll.Clips.Active),
        };
        if (_envMode) Roll.SetOverlay(_envOverlay);
        PaintFold();   // another track's clip may be folded differently
    }

    // Note audition (#46): the speaker chip. One app-wide setting, so every open editor's
    // chip follows a flip made in another.
    private static Control AuditionControl()
    {
        var b = new ToggleButton
        {
            Content = new Glyph(GlyphKind.Speaker, 14), Padding = new Thickness(8, 0), Classes = { "chip", "flat" },
            IsChecked = PianoRollView.AuditionEnabled,
        };
        ToolTip.SetTip(b, Loc.T("clip_editor.hear_notes_as_you_place"));
        b.Click += (_, _) => PianoRollView.SetAuditionEnabled(b.IsChecked == true);
        void Sync() => b.IsChecked = PianoRollView.AuditionEnabled;
        b.AttachedToVisualTree += (_, _) => { Sync(); PianoRollView.AuditionToggled += Sync; };
        b.DetachedFromVisualTree += (_, _) => PianoRollView.AuditionToggled -= Sync;
        return b;
    }

    // Note colour by articulation (specs/085, FR-015): the palette chip. App-wide like the speaker,
    // so every open editor's chip follows a flip made in another.
    private static Control NoteColourControl()
    {
        var b = new ToggleButton
        {
            Content = new Glyph(GlyphKind.Palette, 14), Padding = new Thickness(8, 0), Classes = { "chip" },
            IsChecked = PianoRollView.NoteColorByArticulation,
        };
        ToolTip.SetTip(b, Loc.T("articulations.colour.chip_tip"));
        b.Click += (_, _) => PianoRollView.SetNoteColorByArticulation(b.IsChecked == true);
        void Sync() => b.IsChecked = PianoRollView.NoteColorByArticulation;
        b.AttachedToVisualTree += (_, _) => { Sync(); PianoRollView.NoteColorModeChanged += Sync; };
        b.DetachedFromVisualTree += (_, _) => PianoRollView.NoteColorModeChanged -= Sync;
        return b;
    }

    // Fit to notes (⇧F): rows zoom so every note of the clip is in view.
    private static Control FitControl(PianoRollView roll)
    {
        var b = new Button { Content = Loc.T("clip_editor.fit"), Padding = new Thickness(10, 0), Classes = { "chip", "flat" } };
        ToolTip.SetTip(b, Loc.T("clip_editor.fit_to_notes_f"));
        b.Click += (_, _) => roll.FitToNotes();
        return b;
    }

    // The piano roll's snap chip: "Auto · 1/16", live with the roll's zoom; click for the grid menu.
    private static Control SnapControl(PianoRollView roll)
    {
        var (button, chip) = SnapChip.Create(EditorKind.PianoRoll, () => roll.SnapGridState);
        roll.GridChanged += chip.Refresh;
        button.Classes.Add("flat");
        return button;
    }

    /// <summary>The bar length changed (#405): the inspector's Start / Length / selection
    /// read-outs re-count (the roll redraws itself from its BeatsPerBar).</summary>
    public void RecountBars(double startBeat) => _props.Recount(startBeat);

    /// <summary>Follows a clip that was moved or resized in the arrangement while this editor
    /// stayed on screen. The roll's own length is pushed by <c>PianoRollView.SetNotes</c>
    /// (which also refreshes the inspector's LENGTH/LOOP); this carries the pieces that
    /// otherwise keep their construction-time snapshot.</summary>
    public void SetClipBounds(double startBeat, double lengthBeats)
    {
        _props.SetStart(startBeat);
        _envOverlay?.SetLength(lengthBeats);
    }

    private void ShowTab(bool envelopes)
    {
        if (envelopes && _envOverlay is null) { _setTab(0); return; }
        _envMode = envelopes;
        Roll.SetOverlay(envelopes ? _envOverlay : null);
        if (envelopes && _tools.IsVisible) SetTools(false);
    }

    /// <summary>Shows or hides the clip-tools panel. Hiding drops the tool's preview, so
    /// walking away from a half-tweaked generator leaves the clip as it was.</summary>
    private void SetTools(bool show)
    {
        if (show && _envMode) { _setTab(0); ShowTab(false); }
        _tools.IsVisible = show;
        _toolsToggle.IsChecked = show;
        _tools.SetActive(show);
    }

    // ---- scale overlay ("Set Scale"): a switch, then the key and the mode ----
    private Action _syncScale = () => { };
    private TextBlock _keyText = null!, _modeText = null!;
    private Button _dropOutOfScale = null!;

    private Control ScaleControls()
    {
        _keyText = Mono("");
        _modeText = new TextBlock { FontSize = NotaType.Body };
        var sw = SwitchRow(Loc.T("clip_editor.scale"), () => Roll.ScaleOn, () => { Roll.SetScale(!Roll.ScaleOn, Roll.ScaleRoot, Roll.ScaleIndex); PaintScale(); }, out _syncScale);
        var key = Dropdown(_keyText, a => ShowMenu(a, PianoRollView.KeyNames, Roll.ScaleRoot, i => { Roll.SetScale(true, i, Roll.ScaleIndex); PaintScale(); }));
        var mode = Dropdown(_modeText, a => ShowMenu(a, PianoRollView.ScaleNames, Roll.ScaleIndex, i => { Roll.SetScale(true, Roll.ScaleRoot, i); PaintScale(); }));
        // Deletes the notes the overlay dims; live only while some note is out of scale.
        _dropOutOfScale = ClipEditorKit.Button(Loc.T("clip_editor.remove_out_of_scale"), () => Roll.RemoveOutOfScaleNotes());
        _dropOutOfScale.Classes.Add("flat");
        _dropOutOfScale.HorizontalAlignment = HorizontalAlignment.Left;
        _dropOutOfScale.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(_dropOutOfScale, Loc.T("clip_editor.delete_every_note_outside_the"));
        Roll.Changed += () => _dropOutOfScale.IsEnabled = Roll.HasOutOfScaleNotes;
        Roll.FoldToggled += _ => PaintScale();   // ⌥⇧F flips it from the keyboard too
        Roll.FoldChanged += PaintFold;           // …and the host switches it with the active clip's track
        // Fold (specs/045): the scale's rows, or a Drum Rack's pads, and nothing else.
        _fold = SwitchRow(Loc.T("clip_editor.fold"), () => Roll.Folded, () => { Roll.SetFold(!Roll.Folded, user: true); PaintScale(); }, out _syncFold);
        PaintScale();
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { sw, key, mode, _fold, _dropOutOfScale } };
    }

    private Action _syncFold = () => { };
    private Control _fold = null!;

    private void PaintFold()
    {
        _syncFold();
        string what = Roll.FoldShowsPads ? Loc.T("clip_editor.only_the_pads") : Roll.ScaleOn ? Loc.T("clip_editor.only_the_scales_notes") : Loc.T("clip_editor.only_the_notes_in_use");
        string tip = MenuKit.Keys(Loc.F("clip_editor.fold_show_f", what));
        if (Roll.FoldHasNothing) tip += Roll.FoldShowsPads ? "\nThe rack has no pads yet" : "\nSet a scale or add notes to fold";
        ToolTip.SetTip(_fold, tip);
    }

    private void PaintScale()
    {
        _syncScale();
        _keyText.Text = PianoRollView.KeyNames[Roll.ScaleRoot];
        _modeText.Text = PianoRollView.ScaleNames[Roll.ScaleIndex];
        var ink = Roll.ScaleOn ? NotaPalette.TextPrimary : NotaPalette.TextDisabled;
        _keyText.Foreground = ink;
        _modeText.Foreground = ink;
        _dropOutOfScale.IsEnabled = Roll.HasOutOfScaleNotes;
        PaintFold();
    }

    // ---- envelope overlay: a wash over the notes, the curve, a target picker ----------
    private sealed class EnvOverlay : UserControl
    {
        private static readonly string[] Targets = { Loc.T("common.velocity"), Loc.T("common.volume") };
        private readonly IAudioEngine _engine;
        private readonly int _trackId, _clipIndex;
        private readonly EnvCanvas _canvas;
        private readonly TextBlock _targetText;
        private MidiClipEnvelope _target = MidiClipEnvelope.Velocity;

        public EnvOverlay(PianoRollView roll, IAudioEngine engine, int trackId, int clipIndex, double lengthBeats)
        {
            _engine = engine; _trackId = trackId; _clipIndex = clipIndex;
            _canvas = new EnvCanvas(roll, lengthBeats) { Committed = OnCommitted };
            _targetText = new TextBlock { Text = Targets[0], FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center };

            var chip = new Border
            {
                Height = 22, Background = NotaPalette.Panel, BorderBrush = NotaPalette.BorderDefault, BorderThickness = new Thickness(1),
                CornerRadius = NotaRadius.Field, Padding = new Thickness(8, 0), Margin = new Thickness(10, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = Loc.T("clip_editor.env"), FontSize = 8.5, FontWeight = FontWeight.Medium,
                            Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
                        },
                        _targetText,
                        new Glyph(GlyphKind.ChevronDown, 8) { Foreground = NotaPalette.TextDisabled, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            };
            chip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                ShowMenu(chip, Targets, _target == MidiClipEnvelope.Volume ? 1 : 0, i =>
                {
                    _target = i == 1 ? MidiClipEnvelope.Volume : MidiClipEnvelope.Velocity;
                    _targetText.Text = Targets[i];
                    Load();
                });
            };
            ToolTip.SetTip(chip, Loc.T("clip_editor.click_to_add_a_point_2"));
            Content = new Grid
            {
                Children =
                {
                    new Border { Background = NotaPalette.Wash(NotaPalette.BgSunken, 0xB3), IsHitTestVisible = false },
                    _canvas,
                    chip,
                },
            };
            Load();
        }

        public void SetLength(double lengthBeats) => _canvas.SetLength(lengthBeats);

        /// <summary>Editor beat where this clip starts (several clips open; 0 for one).</summary>
        public double Offset { get => _canvas.Offset; init => _canvas.Offset = value; }

        private void Load()
        {
            var pts = _engine.GetMidiClipEnvelope(_trackId, _clipIndex, _target);
            var b = new double[pts.Length]; var v = new double[pts.Length]; var c = new float[pts.Length];
            for (int i = 0; i < pts.Length; i++) { b[i] = pts[i].Beat; v[i] = pts[i].Value; c[i] = pts[i].Curve; }
            _canvas.SetPoints(b, v, c);
        }

        private void OnCommitted(double[] beats, double[] values, float[] curves)
        {
            var pts = new AutomationPoint[beats.Length];
            for (int i = 0; i < beats.Length; i++) pts[i] = new AutomationPoint(beats[i], (float)values[i], curves[i]);
            _engine.SetMidiClipEnvelope(_trackId, _clipIndex, _target, pts);
        }
    }

    private sealed class EnvPt { public double Beat; public double Val; public float Curve; }

    // Custom-drawn envelope editor (0..1 over clip-local beats) on the roll's beat axis.
    // Points carry a per-segment curve (M9-D): drag a point to move it, drag a segment
    // line to bend it, right-click/double-click a point or segment to delete / reset to
    // linear. A brass line; nodes in Ink 3 ringed with the well, the one in hand in brass.
    private sealed class EnvCanvas : Control
    {
        private static readonly IPen EnvPen = new Pen(NotaPalette.VizInk, 1.8);      // the curve at rest: neutral
        private static readonly IBrush NodeFill = NotaPalette.TextSecondary;
        private static readonly IBrush NodeHot = NotaPalette.Accent;
        private static readonly IPen NodeRing = new Pen(NotaPalette.BgSunken, 2);
        private static readonly IBrush EmptyInk = NotaPalette.TextTertiary;
        private readonly PianoRollView _roll;
        private readonly System.Collections.Generic.List<EnvPt> _pts = new();
        private double _clipBeats;
        private int _drag = -1, _hover = -1;
        private EnvPt? _bend;
        private const double HandlePx = 7;

        public Action<double[], double[], float[]>? Committed;
        public EnvCanvas(PianoRollView roll, double clipBeats)
        {
            _roll = roll;
            _clipBeats = Math.Max(1e-6, clipBeats);
            Background = Brushes.Transparent;   // take the pointer across the whole grid
        }

        public IBrush? Background { get; init; }

        // The clip was trimmed/stretched in the arrangement: re-span the beat axis. Points keep
        // their beats (the engine clamps them to the new length), so only the mapping changes.
        public void SetLength(double clipBeats)
        {
            double v = Math.Max(1e-6, clipBeats);
            if (Math.Abs(v - _clipBeats) < 1e-9) return;
            _clipBeats = v;
            InvalidateVisual();
        }

        public void SetPoints(double[] beats, double[] values, float[] curves)
        {
            _pts.Clear();
            for (int i = 0; i < beats.Length; i++) _pts.Add(new EnvPt { Beat = beats[i], Val = values[i], Curve = curves[i] });
            InvalidateVisual();
        }

        /// <summary>Editor beat of the clip's beat 0 (specs/029).</summary>
        public double Offset { get; set; }
        private double BeatToX(double beat, double w) => _roll.BeatToX(beat + Offset);
        private double XToBeat(double x, double w) => Math.Clamp(_roll.XToBeat(x) - Offset, 0, _clipBeats);
        private static double ValToY(double v, double h) { double pad = 6; return pad + (1 - Math.Clamp(v, 0, 1)) * (h - 2 * pad); }
        private static double YToVal(double y, double h) { double pad = 6; return Math.Clamp((h - pad - y) / Math.Max(1, h - 2 * pad), 0, 1); }
        private static double Shape(double t, float curve) => Nota.Application.Editing.AutomationCurve.Shape(t, curve);

        private int HitPoint(double x, double y, double w, double h)
        {
            for (int i = 0; i < _pts.Count; i++)
                if (Math.Abs(BeatToX(_pts[i].Beat, w) - x) <= HandlePx && Math.Abs(ValToY(_pts[i].Val, h) - y) <= HandlePx) return i;
            return -1;
        }
        // The left point of the segment whose (curved) line is under (x,y), or null.
        private EnvPt? HitSegment(double x, double y, double w, double h)
        {
            var ord = Sorted();
            double beat = XToBeat(x, w);
            for (int k = 1; k < ord.Count; k++)
            {
                var a = ord[k - 1]; var b = ord[k];
                if (beat < a.Beat || beat > b.Beat) continue;
                double span = b.Beat - a.Beat;
                if (span <= 0) return null;
                double vy = a.Val + (b.Val - a.Val) * Shape((beat - a.Beat) / span, a.Curve);
                return Math.Abs(ValToY(vy, h) - y) <= 6 ? a : null;
            }
            return null;
        }
        private System.Collections.Generic.List<EnvPt> Sorted()
        {
            var ord = new System.Collections.Generic.List<EnvPt>(_pts);
            ord.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            return ord;
        }
        private void Commit()
        {
            _pts.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            var beats = new double[_pts.Count]; var vals = new double[_pts.Count]; var curves = new float[_pts.Count];
            for (int i = 0; i < _pts.Count; i++) { beats[i] = _pts[i].Beat; vals[i] = _pts[i].Val; curves[i] = _pts[i].Curve; }
            Committed?.Invoke(beats, vals, curves);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            double w = Bounds.Width, h = Bounds.Height;
            var p = e.GetPosition(this);
            bool right = e.GetCurrentPoint(this).Properties.IsRightButtonPressed;
            int hit = HitPoint(p.X, p.Y, w, h);
            if (hit >= 0)
            {
                if (right || e.ClickCount == 2) { _pts.RemoveAt(hit); Commit(); InvalidateVisual(); }
                else { _drag = hit; e.Pointer.Capture(this); }
                e.Handled = true;
                return;
            }
            // On a segment line? Bend it (or reset its curve).
            if (HitSegment(p.X, p.Y, w, h) is { } seg)
            {
                if (right || e.ClickCount == 2) { seg.Curve = 0f; Commit(); InvalidateVisual(); }
                else { _bend = seg; e.Pointer.Capture(this); }
                e.Handled = true;
                return;
            }
            if (right) return;
            var np = new EnvPt { Beat = XToBeat(p.X, w), Val = YToVal(p.Y, h) };   // add + grab
            _pts.Add(np);
            _drag = _pts.IndexOf(np);
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _roll.RouteWheel(e, e.GetPosition(this).X);

        protected override void OnPointerExited(PointerEventArgs e)
        {
            if (_hover != -1) { _hover = -1; InvalidateVisual(); }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var p = e.GetPosition(this);
            if (_drag < 0 && _bend is null)
            {
                int hv = HitPoint(p.X, p.Y, Bounds.Width, Bounds.Height);
                if (hv != _hover) { _hover = hv; InvalidateVisual(); }
            }
            if (_drag >= 0)
            {
                _pts[_drag].Beat = XToBeat(p.X, Bounds.Width);
                _pts[_drag].Val = YToVal(p.Y, Bounds.Height);
                InvalidateVisual();
            }
            else if (_bend is { } bl)
            {
                // Bend so the segment midpoint reaches the pointer value (M9-D law).
                var ord = Sorted();
                int k = ord.IndexOf(bl);
                if (k < 0 || k + 1 >= ord.Count) return;
                double v0 = bl.Val, v1 = ord[k + 1].Val;
                if (Math.Abs(v1 - v0) < 1e-4) { bl.Curve = 0f; InvalidateVisual(); return; }
                double frac = Math.Clamp((YToVal(p.Y, Bounds.Height) - v0) / (v1 - v0), 0.01, 0.99);
                bl.Curve = Nota.Application.Editing.AutomationCurve.FromMidpoint(frac);
                InvalidateVisual();
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_drag < 0 && _bend is null) return;
            _drag = -1; _bend = null; e.Pointer.Capture(null); Commit();
        }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (Background is not null) ctx.FillRectangle(Background, new Rect(0, 0, w, h));
            if (_pts.Count == 0)   // empty state: one Ink 5 line
            {
                var ft = new NotaFormattedText(Loc.T("clip_editor.click_to_add_a_point"), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, NotaType.Body, EmptyInk);
                ctx.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
                return;
            }
            if (_pts.Count == 0) return;
            var ord = Sorted();
            var pen = EnvPen;
            double fy = ValToY(ord[0].Val, h);
            ctx.DrawLine(pen, new Point(Math.Max(0, BeatToX(0, w)), fy), new Point(BeatToX(ord[0].Beat, w), fy));
            for (int i = 1; i < ord.Count; i++)
            {
                var a = ord[i - 1]; var b = ord[i];
                double ax = BeatToX(a.Beat, w), ay = ValToY(a.Val, h), bx = BeatToX(b.Beat, w), by = ValToY(b.Val, h);
                if (a.Curve == 0f) { ctx.DrawLine(pen, new Point(ax, ay), new Point(bx, by)); continue; }
                Point prev = new(ax, ay);
                int steps = Nota.Application.Editing.AutomationCurve.DrawSteps(bx - ax);
                for (int s = 1; s <= steps; s++)
                {
                    double tt = s / (double)steps;
                    double vy = a.Val + (b.Val - a.Val) * Shape(tt, a.Curve);
                    Point cur = new(ax + (bx - ax) * tt, ValToY(vy, h));
                    ctx.DrawLine(pen, prev, cur); prev = cur;
                }
            }
            double ly = ValToY(ord[^1].Val, h);
            ctx.DrawLine(pen, new Point(BeatToX(ord[^1].Beat, w), ly), new Point(Math.Min(w, BeatToX(_clipBeats, w)), ly));
            for (int i = 0; i < _pts.Count; i++)
            {
                var p = _pts[i];
                bool hot = i == _drag || i == _hover;
                ctx.DrawEllipse(hot ? NodeHot : NodeFill, NodeRing, new Point(BeatToX(p.Beat, w), ValToY(p.Val, h)), 4.5, 4.5);
            }
        }
    }
}
