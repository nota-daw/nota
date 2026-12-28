// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The MIDI clip editor's Clip and Notes sections of the side panel (specs/125): Clip — the
// Clip | Track switch for arrangement clips, Start and Length in bars.beats.16ths, the Loop
// switch and the loop's length (each dragged or typed; they move, resize and loop the clip
// through the host's ClipGeometry, US10 — a Session slot has no Start and always loops),
// Auto expand; Notes — the selection's read-outs (the selected note's pitch,
// start, length and velocity, or the count, range and velocity of several, each typed into in
// place), Quantize with its own step and strength, and Transpose (− value +). The selection
// also reads as one line for the status line. Edits drive the PianoRollView; read-outs follow
// its Changed event.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application.Editing;
using static Nota.App.ClipEditorKit;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ClipPropsView
{
    // Quantize steps (the app-wide Settings.QuantizeStep, independent of the snap grid and
    // the zoom): straight divisions coarse to fine, then triplets. No bar steps.
    private static readonly GridStep[] QuantizeSteps =
    {
        GridStep.Of(4, false), GridStep.Of(3, false), GridStep.Of(2, false), GridStep.Of(1, false), GridStep.Of(0, false),
        GridStep.Of(4, true), GridStep.Of(3, true), GridStep.Of(2, true), GridStep.Of(1, true), GridStep.Of(0, true),
    };

    private const double LabelW = 64;

    private readonly PianoRollView _roll;
    private readonly ClipGeometry? _geometry;
    private double _startBeat;
    private readonly ClipBeatField? _start;
    private readonly ClipBeatField _length, _loopLength;
    private readonly Action _syncLoop;
    private readonly TextBlock _transposeText = Mono("");
    private readonly TextBlock _gridText = Mono("");
    private readonly TextBlock _selText = StripLabel(Loc.T("clip_props.no_notes_selected"));
    private readonly WrapPanel _selFields = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, ItemSpacing = 12, LineSpacing = 4 };
    private readonly Control _vibrato;
    private int _transpose;

    /// <summary>The Clip section's body.</summary>
    public Control ClipBody { get; }

    /// <summary>The Notes section's body.</summary>
    public Control NotesBody { get; }

    /// <summary>Rows the panel may move to "More…": the Clip | Track switch and Strength.</summary>
    public Control[] ClipSecondary { get; }
    public Control[] NotesSecondary { get; }

    /// <summary>The selection in one line, for the status line.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>The selection changed (the status line re-reads <see cref="Summary"/>).</summary>
    public event Action? SummaryChanged;

    /// <param name="mode">The Clip | Track switch (specs/059) leading the Clip section; none for
    /// a Session slot.</param>
    /// <param name="geometry">How Start, Length and Loop read and change the active clip; none
    /// leaves them read-only.</param>
    public ClipPropsView(PianoRollView roll, double startBeat, Control? mode = null, ClipGeometry? geometry = null)
    {
        _roll = roll;
        _geometry = geometry;
        _startBeat = startBeat;
        _gridText.Text = roll.Grids.Quantize.Label;

        // Clip — Start and Length move and resize the clip; Loop repeats its content, the loop's
        // length beside the switch while it is on. A Session slot has no Start and always loops,
        // so its switch shows on and unavailable. An arrangement clip leads with its Clip | Track
        // switch (specs/059).
        int Bpb() => Meter.BeatsPerBar;
        bool alwaysLoops = geometry?.Loop is null;
        double ClipLength() => geometry?.Length() ?? _roll.ActiveLengthBeats;
        if (geometry is null || geometry.Start is not null)
            _start = new ClipBeatField(() => geometry?.Start?.Invoke() ?? _startBeat, Position,
                t => BeatText.ParsePosition(t, Bpb()), geometry?.MoveTo, 0, Loc.T("common.start"), _roll);
        _length = new ClipBeatField(ClipLength, Duration, t => BeatText.ParseDuration(t, Bpb()),
            geometry?.Resize, 0.25, Loc.T("common.length"), _roll);
        _loopLength = new ClipBeatField(() => geometry?.Loop?.Invoke() ?? ClipLength(), Duration,
            t => BeatText.ParseDuration(t, Bpb()), alwaysLoops ? null : v => geometry!.SetLoop?.Invoke(v) == true,
            0.25, Loc.T("clip_props.loop_length"), _roll);
        _loopLength.Control.Width = 76;
        bool Looping() => alwaysLoops || geometry!.Loop!() is not null;
        var loop = SwitchRow(Loc.T("common.loop"), Looping, () =>
        {
            if (alwaysLoops || geometry!.SetLoop is not { } setLoop) return;
            setLoop(Looping() ? null : ClipLength());
            OnRollChanged();
        }, out _syncLoop, _loopLength.Control);
        loop.IsEnabled = !alwaysLoops && geometry!.SetLoop is not null;
        ToolTip.SetTip(loop, alwaysLoops ? Loc.T("clip_props.slot_always_loops") : Loc.T("clip_props.loop_tip"));
        var clip = new StackPanel { Spacing = 8 };
        if (mode is not null) clip.Children.Add(mode);
        if (_start is not null) clip.Children.Add(Row(Loc.T("common.start"), _start.Control));
        clip.Children.Add(Row(Loc.T("common.length"), _length.Control));
        clip.Children.Add(loop);
        if (roll.CanAutoExpand)
        {
            Action sync = () => { };
            var expand = SwitchRow(Loc.T("clip_props.auto_expand_midi"), () => roll.AutoExpand,
                () => { roll.SetAutoExpand(!roll.AutoExpand); sync(); }, out sync);
            clip.Children.Add(expand);
        }
        ClipBody = clip;
        ClipSecondary = mode is null ? Array.Empty<Control>() : new[] { mode };

        // Quantize — its own step (not the snap grid, which follows the zoom), one-tap
        // Quantize at the strength below it.
        var step = Dropdown(_gridText, a => ShowMenu(a, Array.ConvertAll(QuantizeSteps, q => q.Label),
            Array.IndexOf(QuantizeSteps, _roll.Grids.Quantize), i =>
            {
                _roll.Grids.SetQuantize(QuantizeSteps[i]);
                _gridText.Text = QuantizeSteps[i].Label;
            }));
        var qButton = ClipEditorKit.Button(Loc.T("common.quantize"), _roll.Quantize);
        // Strength: the shell slider, its value inside (style guide § Slider: quantize strength).
        static string Pct(double v) => string.Format(NotaNum.Culture, "{0:0} %", v * 100);
        var strength = new MiniFader(_roll.QuantizeStrength, 1) { Default = 0.8, Text = Pct };
        strength.ValueChanged += v => _roll.QuantizeStrength = v;
        ValueEntry.Attach(strength, strength.EntryField(Loc.T("clip_props.strength"), Pct));
        var strengthRow = Row(Loc.T("clip_props.strength"), strength);

        // Transpose — − value +; the value is ink 1 while it is off zero.
        _transposeText.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        var minus = GlyphButton(GlyphKind.Minus, () => Transpose(-1));
        var plus = GlyphButton(GlyphKind.Plus, () => Transpose(1));
        var transposer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
        transposer.Children.Add(minus);
        var value = Field(_transposeText);
        Grid.SetColumn(value, 1); transposer.Children.Add(value);
        Grid.SetColumn(plus, 2); transposer.Children.Add(plus);

        // Selection — labelled read-outs (Pitch / Start / Length / Velocity for one note, Notes /
        // Range / Velocity for several), or "No notes selected"; each typed into in place.
        var depth = VibratoSlider(25, 0, 100, "0");
        var rate = VibratoSlider(5.5, 4, 8, "0.0");
        var phase = VibratoSlider(0, -1, 1, "0.00");
        var delay = VibratoSlider(50, 0, 1000, "0");
        var fade = VibratoSlider(50, 10, 1000, "0");
        var controller = new NumericUpDown { Classes = { "field" }, Value = -1, Minimum = -1, Maximum = 119, Increment = 1 };
        var depthLabel = Loc.T("clip_props.vibrato_depth");
        var depthRow = Row(depthLabel, depth);
        var vibratoStatus = RowLabel("", double.NaN);
        vibratoStatus.TextWrapping = TextWrapping.Wrap;

        bool PitchOutput() => controller.Value.GetValueOrDefault(-1) < 0;
        void ApplyVibrato(bool replaceBend)
        {
            vibratoStatus.Text = _roll.GenerateVibrato(depth.Value, rate.Value + 4, phase.Value - 1,
                delay.Value / 1000, (fade.Value + 10) / 1000, (int)(controller.Value ?? -1),
                replaceBend);
            vibratoStatus.IsVisible = !string.IsNullOrEmpty(vibratoStatus.Text);
        }
        var generate = ClipEditorKit.Button(Loc.T("clip_props.vibrato_generate"), () => ApplyVibrato(false));
        var replace = ClipEditorKit.Button(Loc.T("clip_props.vibrato_replace"), () => ApplyVibrato(true));
        ToolTip.SetTip(replace, Loc.T("clip_props.vibrato_replace_tip"));
        controller.ValueChanged += (_, _) =>
        {
            bool pitch = PitchOutput();
            rate.IsEnabled = pitch;
            phase.IsEnabled = replace.IsVisible = pitch;
            ((TextBlock)depthRow.Children[0]).Text = pitch ? depthLabel : Loc.T("clip_props.vibrato_cc_depth");
        };
        var manual = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                depthRow,
                Row(Loc.T("clip_props.vibrato_rate"), rate),
                Row(Loc.T("clip_props.vibrato_phase"), phase),
                Row(Loc.T("clip_props.vibrato_delay"), delay),
                Row(Loc.T("clip_props.vibrato_fade"), fade),
                Row(Loc.T("clip_props.vibrato_cc"), controller),
                generate,
                replace,
                vibratoStatus,
            },
        };
        _vibrato = PitchInspector(manual);
        vibratoStatus.IsVisible = false;
        ToolTip.SetTip(controller, Loc.T("clip_props.vibrato_cc_tip"));
        NotesBody = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                _selText, _selFields,
                Row(Loc.T("common.quantize"), Pair(step, qButton)),
                strengthRow,
                Row(Loc.T("clip_props.transpose"), transposer),
                _vibrato,
            },
        };
        NotesSecondary = new Control[] { strengthRow };

        PaintTranspose();
        OnRollChanged();
        _roll.Changed += OnRollChanged;
    }

    private static MiniFader VibratoSlider(double value, double minimum, double maximum, string format)
        => new(value - minimum, maximum - minimum)
        {
            Default = value - minimum,
            Text = raw => (raw + minimum).ToString(format, NotaNum.Culture),
        };

    // A label in the left column, the control filling the rest.
    private static Grid Row(string label, Control control)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions($"{LabelW},*"), ColumnSpacing = 8 };
        g.Children.Add(RowLabel(label, LabelW));
        Grid.SetColumn(control, 1); g.Children.Add(control);
        return g;
    }

    /// <summary>Re-reads Start, Length and Loop after the clip moved, was trimmed or re-looped in
    /// the arrangement (or the active clip changed). They also follow the roll's Changed event.</summary>
    public void SetStart(double startBeat)
    {
        _startBeat = startBeat;
        PaintClip();
    }

    /// <summary>The bar length changed (#405): every bar.beat read-out re-counts.</summary>
    public void Recount(double startBeat)
    {
        SetStart(startBeat);
        OnRollChanged();
    }

    private void OnRollChanged()
    {
        PaintClip();
        PaintSelection();
    }

    private void PaintClip()
    {
        _start?.Refresh();
        _length.Refresh();
        _loopLength.Refresh();
        _syncLoop();
        _loopLength.Control.IsVisible = _geometry?.Loop is null || _geometry.Loop() is not null;
    }

    private void Transpose(int d)
    {
        _transpose += d;
        PaintTranspose();
        _roll.TransposeBy(d);
    }

    private void PaintTranspose()
    {
        _transposeText.Text = Semis(_transpose);
        _transposeText.Foreground = _transpose != 0 ? NotaPalette.TextPrimary : NotaPalette.TextSecondary;
    }

    private void PaintSelection()
    {
        var sel = _roll.SelectedNotes();
        var summary = new System.Collections.Generic.List<string>();
        _selText.IsVisible = sel.Count == 0;
        _selFields.IsVisible = _vibrato.IsVisible = sel.Count > 0;
        _selFields.Children.Clear();
        if (sel.Count == 1)
        {
            var n = sel[0];
            Field(Loc.T("common.pitch"), PianoRollView.NoteName(n.Pitch), PianoRollView.NoteField.Pitch);
            Field(Loc.T("common.start"), Position(n.StartBeat), PianoRollView.NoteField.Start);
            Field(Loc.T("common.length"), string.Format(NotaNum.Culture, "{0:0.##}/16", n.LengthBeats * 4), PianoRollView.NoteField.Length);
            Field(Loc.T("common.velocity"), Vel(n.Velocity).ToString(NotaNum.Culture), PianoRollView.NoteField.Velocity);
        }
        else if (sel.Count > 1)
        {
            int lo = sel.Min(n => n.Pitch), hi = sel.Max(n => n.Pitch);
            int vLo = sel.Min(n => Vel(n.Velocity)), vHi = sel.Max(n => Vel(n.Velocity));
            Field(Loc.T("clip_props.notes"), sel.Count.ToString(NotaNum.Culture));
            Field(Loc.T("common.range"), lo == hi ? PianoRollView.NoteName(lo) : $"{PianoRollView.NoteName(lo)}–{PianoRollView.NoteName(hi)}", PianoRollView.NoteField.Pitch);
            Field(Loc.T("common.velocity"), vLo == vHi ? vLo.ToString(NotaNum.Culture) : $"{vLo}–{vHi}", PianoRollView.NoteField.Velocity);
        }
        string line = sel.Count == 0 ? Loc.T("clip_props.no_notes_selected") : string.Join(" · ", summary);
        if (line != Summary) { Summary = line; SummaryChanged?.Invoke(); }

        void Field(string label, string value, PianoRollView.NoteField? field = null)
        {
            summary.Add(label + " " + value);
            var pair = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 5 };
            pair.Children.Add(StripLabel(label));
            var readout = Mono(value, NotaType.Body);
            if (field is { } target)
                ValueEntry.AttachPlainReadout(readout, typed =>
                {
                    if (ParseNoteValue(target, typed) is double number) _roll.EditSelectedNoteField(target, number);
                });
            if (field == PianoRollView.NoteField.Velocity)
                readout.PointerWheelChanged += (_, e) =>
                {
                    e.Handled = true;
                    _roll.WheelSelectionVelocity(WheelInput.Notches(e.Delta.Y),
                        (e.KeyModifiers & Avalonia.Input.KeyModifiers.Shift) != 0);
                };
            pair.Children.Add(readout);
            _selFields.Children.Add(pair);
        }
    }

    internal static double? ParseNoteValue(PianoRollView.NoteField field, string typed)
    {
        typed = typed.Trim();
        if (field == PianoRollView.NoteField.Pitch)
        {
            string normalized = typed.Replace('-', '\u2212');
            for (int pitch = 0; pitch <= 127; pitch++)
                if (string.Equals(normalized, PianoRollView.NoteName(pitch).Replace('-', '\u2212'), StringComparison.OrdinalIgnoreCase))
                    return pitch;
        }
        if (field == PianoRollView.NoteField.Start)
        {
            var parts = typed.Split('.');
            if (parts.Length == 3 && int.TryParse(parts[0], out int bar)
                && int.TryParse(parts[1], out int beat) && int.TryParse(parts[2], out int sixteenth))
            {
                int beatsPerBar = Meter.BeatsPerBar;
                return bar >= 1 && beat >= 1 && beat <= beatsPerBar && sixteenth >= 1 && sixteenth <= 4
                    ? (bar - 1d) * beatsPerBar + beat - 1 + (sixteenth - 1) / 4d : null;
            }
        }
        bool sixteenths = field == PianoRollView.NoteField.Length && typed.EndsWith("/16", StringComparison.Ordinal);
        if (sixteenths) typed = typed[..^3];
        return double.TryParse(typed, System.Globalization.NumberStyles.Float, NotaNum.Culture, out double value)
            ? sixteenths ? value / 4 : value : null;
    }

    private static int Vel(float v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 127);
}
