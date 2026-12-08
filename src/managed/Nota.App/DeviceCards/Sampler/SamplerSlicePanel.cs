// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Infrastructure;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class SamplerSlicePanel : Grid
{
    private static readonly int[] BeatDivisions = [1, 2, 4, 6, 8, 12, 16, 24, 32, 48, 64];

    private readonly ISamplerAccess _access;
    private readonly SamplerSliceWave _wave;
    private readonly Control _classicWave, _classicControls;
    private readonly Grid _sliceControls, _warpBar;
    private readonly DragNumber _bpm, _formant;
    private readonly TextBlock _bpmUnknown, _noteText, _warpInfo;
    private readonly Border _bpmPill, _bpmHalf, _bpmDouble, _detectBtn, _revBtn, _generateBtn, _removeBtn, _midiBtn, _rackBtn;
    private readonly Border _noteBox, _formantBox;
    private readonly Knob _fadeInKnob, _fadeOutKnob;
    private readonly TextBlock _fadeInVal, _fadeOutVal;
    private readonly Action _syncSlice, _syncPlayback, _syncMethod, _syncGate, _syncSliceLoop, _syncWarp;
    private readonly Action<bool> _showLoop;
    private readonly Func<(long Start, long End)> _window;
    private readonly Action _statusChanged;
    private readonly List<Action> _repaints = [];

    public bool IsSliced => _program.Enabled;
    public bool CanLoop => _program.Playback == SamplerPlayback.Repitch;
    public SamplerPlayback Playback => _program.Playback;
    public SamplerWarpMode WarpMode => _program.WarpMode;
    public double Bpm => _program.Bpm;
    public int VoiceLimit => _program.VoiceLimit;
    public IReadOnlyList<SamplerWarpMarker> WarpMarkers => _program.WarpMarkers;
    public string StatusText { get; private set; } = "";

    private SamplerSliceProgram _program = SamplerSliceProgram.Default;
    private SamplerSlice[] _regions = [];
    private byte[] _state = [];
    private long _start, _end, _selected;
    private int _methodIdx;
    private double _sensitivity = 55, _regionsCount = 8;
    private int _divisionIndex = 6; // 1/16
    private bool _syncing, _cutRunning, _cutDirty, _detectBusy, _bpmDragging, _formantDragging, _edgeDragging, _initialized, _resliceOnEnable, _reverseOn;
    private bool Busy => _cutRunning || _detectBusy;
    private string _message = "";
    private int _tick, _cutGen, _tempoGen;
    private Func<SamplerSliceProgram, bool>? _applyProgram;

    public void SetVoiceLimit(int voices)
        => _applyProgram?.Invoke(_program with { VoiceLimit = Math.Clamp(voices, 1, 16) });

    public void SetWarpMarkers(IReadOnlyList<SamplerWarpMarker> markers)
        => _applyProgram?.Invoke(_program.WithWarpMarkers(markers));

    public SamplerSlicePanel(ISamplerAccess access, Control classicWave, Control classicControls, Control sliceGainKnob,
        float[] pcm, int channels, long frames, double sampleRate, long sampleId, string name,
        Func<(long Start, long End)> window, Action<int> beginEdge, Action<int, double> moveEdge, Action<int> endEdge, Action<int> resetEdge,
        Func<bool> reverse, Action<bool> setReverse,
        Func<double> editBeat, Action changed, Action<bool> showLoop, Action statusChanged)
    {
        _access = access;
        _classicWave = classicWave;
        _classicControls = classicControls;
        _window = window;
        _showLoop = showLoop;
        _statusChanged = statusChanged;
        _reverseOn = reverse();

        _wave = new SamplerSliceWave(pcm, channels, frames, sampleRate);
        _wave.SetEmpty(Loc.T("device.sampler.drop_a_sample_here"));
        bool hasSource = frames > 1 && channels > 0 && frames <= pcm.LongLength / channels && sampleRate > 0;

        bool SourceMatches() => _access.Info(out long current, out _) && current == sampleId;

        bool Apply(SamplerSliceProgram next)
        {
            if (SourceMatches() && _access.SetProgram(next))
            {
                _state = _access.State();
                _program = SamplerSliceProgram.Read(_state);
                ShowProgram();
                return true;
            }
            return false;
        }
        _applyProgram = Apply;

        void SetBpm(double next)
        {
            double clamped = next <= 0 ? 0 : Math.Clamp(next, 20, 400);
            var playback = clamped == 0 && _program.Playback == SamplerPlayback.Sync ? SamplerPlayback.Stretch : _program.Playback;
            if (Apply(_program with { Bpm = clamped, Playback = playback }) && _program.Enabled && _methodIdx == 1 && clamped > 0 && hasSource)
                ResliceGrid(_start, _end, commit: true);
        }

        // ---- Top bar: Slice · Repitch/Stretch/Sync · Source BPM (DragNumber + Detect + ÷2/×2) · Reverse ----
        var sliceSwitch = Switch(Loc.T("device.sampler.slice"),
            () => _program.Enabled,
            () =>
            {
                if (_syncing || (!hasSource && !_program.Enabled)) return;
                bool turningOn = !_program.Enabled;
                bool needSlice = turningOn && (_program.Cuts.Count == 0 || _resliceOnEnable);
                _resliceOnEnable = false;
                if (!turningOn) { _cutDirty = false; unchecked { _cutGen++; } }
                if (Apply(_program with { Enabled = turningOn }) && needSlice && hasSource && _methodIdx != 3)
                    ResliceCurrentWindow();
            },
            out _syncSlice,
            dim: () => !hasSource && !_program.Enabled);
        ToolTip.SetTip(sliceSwitch, Loc.T("device.sampler.slice_mode_tip"));

        var playbackSeg = Segments(
            [Loc.T("device.sampler.repitch"), Loc.T("device.sampler.stretch"), Loc.T("device.sampler.sync")],
            () => (int)_program.Playback,
            iv =>
            {
                if (_syncing) return;
                var mode = (SamplerPlayback)iv;
                if (mode == SamplerPlayback.Sync && _program.Bpm <= 0)
                {
                    _message = Loc.T("device.sampler.set_source_bpm");
                    ShowProgram();
                }
                else
                {
                    _message = "";
                    Apply(_program with { Playback = mode });
                }
            },
            out _syncPlayback, padX: 6, fontSize: 7.5);
        ToolTip.SetTip(playbackSeg, Loc.T("device.sampler.playback_mode_tip"));

        _bpm = new DragNumber(120, 20, 400, 0.5, "0.0", fontSize: NotaType.KnobValue) { Width = 34, VerticalAlignment = VerticalAlignment.Center };
        _bpm.GestureBegin += () => _bpmDragging = true;
        _bpm.GestureEnd += () => { _bpmDragging = false; SetBpm(_bpm.Value); };
        _bpmUnknown = new TextBlock
        {
            Text = "—", FontSize = NotaType.KnobValue, FontFamily = NotaFonts.ValuesFamily, Foreground = TextTertiary,
            HorizontalAlignment = HorizontalAlignment.Stretch, TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Ibeam),
        };
        _bpmUnknown.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(_bpmUnknown).Properties.IsLeftButtonPressed) return;
            _bpmUnknown.IsVisible = false;
            _bpm.IsVisible = true;
            _bpm.Value = 120;
            _bpm.BeginEdit();
            e.Handled = true;
        };
        var bpmUnit = new TextBlock
        {
            Text = Loc.T("device.sampler.bpm"), FontSize = NotaType.KnobLabel, Foreground = TextTertiary,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var bpmInner = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
            Children = { new Panel { Width = 34, Children = { _bpm, _bpmUnknown } }, bpmUnit },
        };
        _bpmPill = new Border
        {
            Height = 18, CornerRadius = NotaRadius.Field, BorderThickness = new Thickness(1),
            BorderBrush = BorderDef, Background = NotaPalette.BgSunken, Padding = new Thickness(6, 0),
            VerticalAlignment = VerticalAlignment.Center, Child = bpmInner,
        };
        ToolTip.SetTip(_bpmPill, Loc.T("device.sampler.source_bpm_tip"));

        _detectBtn = Pill(Loc.T("device.sampler.detect"), () => _ = Analyze(false),
            Loc.T("device.sampler.detect_bpm"), enabled: () => hasSource && !Busy);
        _bpmHalf = Pill("÷2", () => { if (_program.Bpm >= 40) SetBpm(_program.Bpm / 2); },
            Loc.T("device.sampler.halve_bpm"), enabled: () => _program.Bpm >= 40, width: 22);
        _bpmDouble = Pill("×2", () => { if (_program.Bpm > 0 && _program.Bpm <= 200) SetBpm(_program.Bpm * 2); },
            Loc.T("device.sampler.double_bpm"), enabled: () => _program.Bpm > 0 && _program.Bpm <= 200, width: 22);
        _revBtn = Pill(Loc.T("device.sampler.rev_short"), () => { if (!_syncing) setReverse(!_reverseOn); },
            Loc.T("device.sampler.reverse_tip"), glyph: GlyphKind.Reverse, on: () => _reverseOn);

        var bpmCluster = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
            Children = { _bpmPill, _detectBtn, _bpmHalf, _bpmDouble },
        };
        var toolbar = new Grid
        {
            Height = 22, ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"), ColumnSpacing = 8,
        };
        toolbar.Children.Add(sliceSwitch);
        Grid.SetColumn(playbackSeg, 1); toolbar.Children.Add(playbackSeg);
        Grid.SetColumn(bpmCluster, 3); toolbar.Children.Add(bpmCluster);
        Grid.SetColumn(_revBtn, 4); toolbar.Children.Add(_revBtn);

        // ---- Conditional Warp strip (visible in Stretch / Sync) ----
        var warpCap = new TextBlock
        {
            Text = NotaText.Label(Loc.T("device.sampler.warp_label")), FontSize = NotaType.KnobLabel,
            FontWeight = FontWeight.Medium, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        };
        var warpSeg = Segments(
            [Loc.T("device.sampler.warp_complex"), Loc.T("device.sampler.warp_pro"), Loc.T("device.sampler.warp_beats"), Loc.T("device.sampler.warp_tones"), Loc.T("device.sampler.warp_texture")],
            () => (int)_program.WarpMode,
            iv => { if (!_syncing) Apply(_program with { WarpMode = (SamplerWarpMode)iv }); },
            out _syncWarp, padX: 5, fontSize: 7.5);
        ToolTip.SetTip(warpSeg, Loc.T("device.sampler.warp_mode_tip"));

        var formantCap = new TextBlock
        {
            Text = NotaText.Label(Loc.T("device.sampler.formant_label")), FontSize = NotaType.KnobLabel,
            FontWeight = FontWeight.Medium, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        };
        _formant = new DragNumber(0, -12, 12, 0.5, "+0.0;−0.0;0.0\u2009st", fontSize: NotaType.KnobValue)
        {
            Width = 42, VerticalAlignment = VerticalAlignment.Center,
        };
        _formant.GestureBegin += () => _formantDragging = true;
        _formant.GestureEnd += () =>
        {
            _formantDragging = false;
            Apply(_program with { FormantShift = (float)Math.Clamp(_formant.Value, -12, 12) });
        };
        _formantBox = new Border
        {
            Height = 17, CornerRadius = NotaRadius.Field, BorderThickness = new Thickness(1),
            BorderBrush = BorderDef, Background = NotaPalette.BgSunken, Padding = new Thickness(5, 0),
            VerticalAlignment = VerticalAlignment.Center, Child = _formant,
        };
        ToolTip.SetTip(_formantBox, Loc.T("device.sampler.formant_tip"));
        _warpInfo = new TextBlock
        {
            FontSize = NotaType.Axis, Foreground = TextTertiary,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        _warpBar = new Grid
        {
            Height = 20, ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,*"), ColumnSpacing = 6,
            Children = { warpCap, warpSeg, formantCap, _formantBox, _warpInfo },
        };
        Grid.SetColumn(warpSeg, 1);
        Grid.SetColumn(formantCap, 2);
        Grid.SetColumn(_formantBox, 3);
        Grid.SetColumn(_warpInfo, 4);

        // ---- Bottom Slice row (Height = 66, matching Pitch and Env tabs) ----
        Control sensCell = null!, divCell = null!, regCell = null!, manualCell = null!;
        var methodSeg = Segments(
            [Loc.T("device.sampler.transients"), Loc.T("device.sampler.beats"), Loc.T("device.sampler.regions"), Loc.T("device.sampler.manual")],
            () => _methodIdx,
            iv =>
            {
                _methodIdx = iv;
                _cutDirty = false;
                unchecked { _cutGen++; }
                ConfigureMethod();
                if (!_syncing && _program.Enabled && _methodIdx != 3 && hasSource) _resliceWindow?.Invoke();
            },
            out _syncMethod, padX: 3, fontSize: 7.5);
        ToolTip.SetTip(methodSeg, Loc.T("device.sampler.slice_method_tip"));

        _generateBtn = Pill(Loc.T("device.sampler.generate_slices"), () => _ = Analyze(true),
            Loc.T("device.sampler.generate_slices_tip"), glyph: GlyphKind.Split,
            enabled: () => hasSource && !Busy && _methodIdx != 3, primary: true);
        _removeBtn = Pill(Loc.T("device.sampler.remove"), () => { if (_selected != 0) EditCut(_selected, 0); },
            Loc.T("device.sampler.remove_marker_tip"), glyph: GlyphKind.Trash,
            enabled: () => _program.Cuts.Any(c => c.Frame == _selected));
        var sliceActionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
            Children = { _generateBtn, _removeBtn },
        };
        var leftBlock = new StackPanel
        {
            Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
            Children = { methodSeg, sliceActionRow },
        };

        sensCell = MakeAmountKnob(Loc.T("device.sampler.sensitivity_label"), (55 - 1) / 99.0,
            v => NotaNum.Pct((float)(Math.Round(1 + v * 99) / 100.0)),
            v => _sensitivity = Math.Round(1 + v * 99),
            Loc.T("device.sampler.sensitivity"), out var sensKnob,
            () => { if (_program.Enabled && _methodIdx == 0 && hasSource) _ = Analyze(true); });
        divCell = MakeAmountKnob(Loc.T("device.sampler.division_label"), 6.0 / (BeatDivisions.Length - 1),
            v => $"1/{BeatDivisions[(int)Math.Round(v * (BeatDivisions.Length - 1))]}",
            v => { _divisionIndex = (int)Math.Round(v * (BeatDivisions.Length - 1)); if (_program.Enabled && _methodIdx == 1 && hasSource) ResliceGrid(_start, _end, commit: false); },
            Loc.T("device.sampler.beat_denominator"), out var divKnob,
            () => { if (_program.Enabled && _methodIdx == 1 && hasSource) ResliceGrid(_start, _end, commit: true); });
        regCell = MakeAmountKnob(Loc.T("device.sampler.regions"), (8 - 2) / 62.0,
            v => NotaNum.Str(Math.Round(2 + v * 62), "0"),
            v => { _regionsCount = Math.Round(2 + v * 62); if (_program.Enabled && _methodIdx == 2 && hasSource) ResliceGrid(_start, _end, commit: false); },
            Loc.T("device.sampler.region_count"), out var regKnob,
            () => { if (_program.Enabled && _methodIdx == 2 && hasSource) ResliceGrid(_start, _end, commit: true); });
        manualCell = MakeAmountKnob(Loc.T("device.sampler.amount"), 0.5, _ => "—", _ => { },
            Loc.T("device.sampler.manual"), out var manualKnob);
        manualKnob.IsDim = true;
        manualKnob.IsHitTestVisible = false;
        Inactive.Set(manualCell, true, interactive: false);

        var amountHost = new Panel
        {
            Width = 40, VerticalAlignment = VerticalAlignment.Center,
            Children = { sensCell, divCell, regCell, manualCell },
        };

        string FormatFade(double norm) => NotaNum.Time(Math.Clamp(norm, 0, 1) * 0.5);
        _fadeInVal = new TextBlock { Text = FormatFade(_program.FadeInSec / 0.5), Foreground = TextPrimary };
        _fadeInKnob = new Knob(_program.FadeInSec / 0.5, 1.0)
        {
            Accent = true, Default = 0.002, Width = NotaSize.KnobInline, Height = NotaSize.KnobInline,
            Format = FormatFade,
        };
        _fadeInKnob.ValueChanged += v => _fadeInVal.Text = FormatFade(v);
        _fadeInKnob.GestureEnd += () => Apply(_program with { FadeInSec = (float)(Math.Clamp(_fadeInKnob.Value, 0, 1) * 0.5) });
        var fadeInCell = KnobCell(Loc.T("device.sampler.fade_in"), _fadeInKnob, _fadeInVal, 38);
        fadeInCell.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(fadeInCell, Loc.T("device.sampler.fade_in_tip"));

        _fadeOutVal = new TextBlock { Text = FormatFade(_program.FadeOutSec / 0.5), Foreground = TextPrimary };
        _fadeOutKnob = new Knob(_program.FadeOutSec / 0.5, 1.0)
        {
            Accent = true, Default = 0.002, Width = NotaSize.KnobInline, Height = NotaSize.KnobInline,
            Format = FormatFade,
        };
        _fadeOutKnob.ValueChanged += v => _fadeOutVal.Text = FormatFade(v);
        _fadeOutKnob.GestureEnd += () => Apply(_program with { FadeOutSec = (float)(Math.Clamp(_fadeOutKnob.Value, 0, 1) * 0.5) });
        var fadeOutCell = KnobCell(Loc.T("device.sampler.fade_out"), _fadeOutKnob, _fadeOutVal, 38);
        fadeOutCell.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(fadeOutCell, Loc.T("device.sampler.fade_out_tip"));

        var sliceKnobs = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { amountHost, fadeInCell, fadeOutCell, sliceGainKnob },
        };

        var gateSeg = Segments(
            [Loc.T("device.sampler.trigger"), Loc.T("device.sampler.gate"), Loc.T("device.sampler.thru")],
            () => (int)_program.Policy,
            iv => { if (!_syncing) Apply(_program with { Policy = (SamplerSlicePolicy)iv }); },
            out _syncGate, padX: 3, fontSize: 7.5);
        ToolTip.SetTip(gateSeg, Loc.T("device.sampler.policy_tip"));

        void StepFirstNote(int delta)
        {
            if (_syncing) return;
            int maxFirst = Math.Max(0, 128 - Math.Max(1, _regions.Length));
            int next = Math.Clamp(_program.FirstNote + delta, 0, maxFirst);
            if (next != _program.FirstNote) Apply(_program with { FirstNote = next });
        }

        _noteText = new TextBlock
        {
            FontSize = 8.5, FontFamily = NotaFonts.ValuesFamily, Foreground = TextPrimary,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _noteBox = new Border
        {
            Height = 17, MinWidth = 24, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            BorderBrush = BorderDef, Background = NotaPalette.BgSunken, Padding = new Thickness(2, 0),
            Child = _noteText,
        };
        _noteBox.PointerWheelChanged += (wt, e) =>
        {
            if (wt is null || WheelInput.Step(e, wt) is not { } step) return;
            e.Handled = true;
            if (step != 0) StepFirstNote(step);
        };
        ToolTip.SetTip(_noteBox, Loc.T("device.sampler.first_note_tip"));
        var noteStepper = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                StepBtn(GlyphKind.Minus, () => StepFirstNote(-1), Loc.T("device.sampler.first_note_down")),
                _noteBox,
                StepBtn(GlyphKind.Plus, () => StepFirstNote(+1), Loc.T("device.sampler.first_note_up")),
            },
        };

        var sliceLoopSeg = Segments(
            [SamplerModel.LoopNames[0], SamplerModel.LoopNames[1], SamplerModel.LoopNames[2]],
            () => (int)_program.SliceLoop,
            iv => { if (!_syncing) Apply(_program with { SliceLoop = (SamplerSliceLoop)iv }); },
            out _syncSliceLoop, padX: 3, fontSize: 7.5);
        ToolTip.SetTip(sliceLoopSeg, Loc.T("device.sampler.slice_loop_tip"));

        var rightTop = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Children = { gateSeg, noteStepper },
        };
        _midiBtn = Pill(Loc.T("device.sampler.midi_short"), () =>
        {
            if (SourceMatches() && _access.CreateMidi(_regions, sampleRate, _program.Bpm, editBeat(), name))
            {
                _message = Loc.T("device.sampler.midi_clip_created");
                ShowProgram();
                changed();
            }
        }, Loc.T("device.sampler.create_midi_clip_tip"), glyph: GlyphKind.Midi,
            enabled: () => _regions.Length > 0);
        _rackBtn = Pill(Loc.T("device.sampler.to_drum_rack"), () =>
        {
            if (SourceMatches() && _access.SliceToDrumRack(_regions, _program, editBeat(), name))
            {
                _message = Loc.T("device.sampler.drum_rack_created");
                ShowProgram();
                changed();
            }
        }, Loc.T("device.sampler.to_drum_rack_tip"), glyph: GlyphKind.Grid,
            enabled: () => _regions.Length > 0);
        var rightBottom = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Children = { sliceLoopSeg, _midiBtn, _rackBtn },
        };
        var rightBlock = new StackPanel
        {
            Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
            Children = { rightTop, rightBottom },
        };

        _sliceControls = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"),
            ColumnSpacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _sliceControls.Children.Add(leftBlock);
        Grid.SetColumn(sliceKnobs, 1); _sliceControls.Children.Add(sliceKnobs);
        Grid.SetColumn(rightBlock, 3); _sliceControls.Children.Add(rightBlock);

        // ---- Assemble Sample page (toolbar · optional warp bar · waveform · 66px bottom row) ----
        RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");
        RowSpacing = 4;
        Margin = new Thickness(7, 5, 7, 0);

        var graphs = new Panel { Children = { _classicWave, _wave } };
        var rowHost = new Border
        {
            Height = 66,
            BorderBrush = NotaPalette.GraphBorder,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 3, 0, 0),
            Child = new Panel { Children = { _classicControls, _sliceControls } },
        };
        Grid.SetRow(_warpBar, 1);
        Grid.SetRow(graphs, 2);
        Grid.SetRow(rowHost, 3);
        Children.Add(toolbar);
        Children.Add(_warpBar);
        Children.Add(graphs);
        Children.Add(rowHost);

        void EditCut(long previous, long next)
        {
            if (previous == 0 && _program.Cuts.Count >= SamplerSliceProgram.MaxSlices - 1) return;
            _cutDirty = false;
            unchecked { _cutGen++; }
            var cuts = _program.Cuts.Where(c => c.Frame != previous);
            _selected = next;
            var edited = next > 0 ? cuts.Append(new SamplerCut(next, true)) : cuts;
            _message = "";
            Apply(_program.WithCuts(edited, _start, _end));
        }

        _wave.Insert += frame => EditCut(0, frame);
        _wave.Move += EditCut;
        _wave.Remove += frame => EditCut(frame, 0);
        _wave.SelectMarker += frame => { _selected = frame; ShowProgram(); };
        _wave.Audition += _access.Audition;
        _wave.EdgeDragBegin += h => { _edgeDragging = true; beginEdge(h); };
        _wave.EdgeMoved += (h, v) => moveEdge(h, v);
        _wave.EdgeDragEnd += h =>
        {
            _edgeDragging = false;
            endEdge(h);
            if (_program.Enabled && _methodIdx != 3 && hasSource) ResliceCurrentWindow();
        };
        _wave.EdgeReset += h =>
        {
            resetEdge(h);
            if (_program.Enabled && _methodIdx != 3 && hasSource) ResliceCurrentWindow();
        };

        SamplerCut[] BuildGridCuts(int method, long from, long to)
        {
            if (from >= to || !hasSource) return Array.Empty<SamplerCut>();
            if (method == 1 && _program.Bpm <= 0) return Array.Empty<SamplerCut>();
            double div = BeatDivisions[_divisionIndex];
            int count = method == 1 ? SamplerSliceProgram.MaxSlices : (int)Math.Clamp(_regionsCount, 2, SamplerSliceProgram.MaxSlices);
            var list = new List<SamplerCut>();
            for (int i = 1; i < count; i++)
            {
                double offset = method == 1
                    ? i * sampleRate * (60 / _program.Bpm) * (4 / div)
                    : i * (to - from) / (double)count;
                long frame = from + (long)Math.Round(offset);
                if (frame >= to) break;
                if (frame > from) list.Add(new SamplerCut(frame, false));
            }
            return list.ToArray();
        }

        void ResliceGrid(long from, long to, bool commit)
        {
            if (_methodIdx == 1 && _program.Bpm <= 0)
            {
                if (commit) { _message = Loc.T("device.sampler.set_source_bpm"); ShowProgram(); }
                return;
            }
            var manual = _program.Cuts.Where(c => c.Manual);
            var generated = BuildGridCuts(_methodIdx, from, to);
            var next = _program.WithCuts(manual.Concat(generated), from, to);
            _message = "";
            if (commit) { _cutDirty = false; unchecked { _cutGen++; } Apply(next); return; }
            _start = from;
            _end = to;
            _regions = next.Slices(from, to);
            _wave.Set(from, to, _regions, next.Cuts, _selected);
        }

        void ResliceCurrentWindow()
        {
            var (f, t) = _window();
            if (_methodIdx == 0) _ = Analyze(true);
            else if (_methodIdx is 1 or 2) ResliceGrid(f, t, commit: true);
        }
        _resliceGrid = ResliceGrid;
        _resliceWindow = ResliceCurrentWindow;

        long[] BuildSliceFrames(int method, double amount, double bpm, long from, long to)
        {
            if (method == 0)
                return SamplerAnalysis.Transients(pcm, channels, (int)from, (int)to, sampleRate, amount / 100);
            var cuts = new List<long>();
            int count = method == 1 ? SamplerSliceProgram.MaxSlices : (int)amount;
            for (int i = 1; i < count; i++)
            {
                double offset = method == 1 ? i * sampleRate * (60 / bpm) * (4 / amount) : i * (to - from) / amount;
                long frame = from + (long)Math.Round(offset);
                if (frame >= to) break;
                if (frame > from) cuts.Add(frame);
            }
            return cuts.ToArray();
        }

        async Task Analyze(bool generate)
        {
            if (generate)
            {
                if (!hasSource || _start >= _end) return;
                _cutDirty = true;
                unchecked { _cutGen++; }
                if (_cutRunning) return;
                _cutRunning = true;
                RepaintAll();
                try
                {
                    while (_cutDirty)
                    {
                        _cutDirty = false;
                        var (from, to) = _window();
                        if (!SourceMatches() || from >= to || !_program.Enabled || _methodIdx == 3) break;
                        int method = _methodIdx;
                        double amount = method switch
                        {
                            0 => _sensitivity,
                            1 => BeatDivisions[_divisionIndex],
                            _ => _regionsCount,
                        };
                        double bpm = _program.Bpm;
                        if (method == 1 && bpm <= 0)
                        {
                            _message = Loc.T("device.sampler.set_source_bpm");
                            ShowProgram();
                            break;
                        }
                        int gen = _cutGen;
                        _message = Loc.T("device.sampler.analyzing");
                        ShowProgram();
                        var generated = await Task.Run(() => BuildSliceFrames(method, amount, bpm, from, to));
                        if (gen != _cutGen || _cutDirty) continue;
                        if (!SourceMatches() || _window() != (from, to) || !_program.Enabled || _methodIdx != method)
                        {
                            _message = "";
                            ShowProgram();
                            continue;
                        }
                        UpdateFromEngine(force: true);
                        var existing = _program.Cuts.Where(c => c.Manual);
                        _message = "";
                        Apply(_program.WithCuts(existing.Concat(generated.Select(f => new SamplerCut(f, false))), from, to));
                    }
                }
                finally
                {
                    _cutRunning = false;
                    RepaintAll();
                }
                return;
            }

            if (_detectBusy || !hasSource || _start >= _end) return;
            long dFrom = _start, dTo = _end;
            int tempoGen = unchecked(++_tempoGen);
            _detectBusy = true;
            RepaintAll();
            try
            {
                _message = Loc.T("device.sampler.analyzing");
                ShowProgram();
                var generated = await Task.Run(() =>
                    SamplerAnalysis.Transients(pcm, channels, (int)dFrom, (int)dTo, sampleRate, 0.55));
                if (!SourceMatches() || _window() != (dFrom, dTo))
                {
                    if (tempoGen == _tempoGen) { _message = ""; ShowProgram(); }
                    return;
                }
                UpdateFromEngine(force: true);
                double detected = await Task.Run(() => SamplerAnalysis.Tempo(generated, sampleRate));
                if (tempoGen != _tempoGen || !SourceMatches() || _window() != (dFrom, dTo)) return;
                _message = detected > 0 ? "" : Loc.T("device.sampler.tempo_not_found");
                if (detected > 0) SetBpm(detected);
                else ShowProgram();
            }
            finally
            {
                _detectBusy = false;
                RepaintAll();
            }
        }

        void ConfigureMethod()
        {
            sensCell.IsVisible = _methodIdx == 0;
            divCell.IsVisible = _methodIdx == 1;
            regCell.IsVisible = _methodIdx == 2;
            manualCell.IsVisible = _methodIdx == 3;
            _syncMethod?.Invoke();
            RepaintAll();
        }

        ConfigureMethod();
        UpdateFromEngine(force: true);
        if (hasSource && frames > 1) _wave.FocusRange((double)_start / frames, (double)_end / frames);
        if (_program.Enabled && _program.Cuts.Count > 0 && _program.Cuts.All(c => c.Manual))
        {
            _methodIdx = 3;
            ConfigureMethod();
        }
        _initialized = true;
    }

    private Action<long, long, bool>? _resliceGrid;
    private Action? _resliceWindow;

    private Control MakeAmountKnob(string label, double initial, Func<double, string> fmt, Action<double> commit,
        string tip, out Knob knob, Action? release = null)
    {
        var value = new TextBlock { Text = fmt(initial), Foreground = TextPrimary };
        var k = new Knob(initial, 1.0)
        {
            Accent = true, Default = initial, Width = NotaSize.KnobInline, Height = NotaSize.KnobInline,
        };
        k.Format = fmt;
        k.ValueChanged += v => { commit(v); value.Text = fmt(v); };
        if (release is not null) k.GestureEnd += release;
        knob = k;
        var cell = KnobCell(label, k, value, 40, emphasised: true);
        cell.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(cell, tip);
        return cell;
    }

    private Border Pill(string text, Action click, string tip, GlyphKind? glyph = null,
        Func<bool>? on = null, Func<bool>? enabled = null, double? width = null, bool primary = false, bool stretch = false)
    {
        var tb = new TextBlock
        {
            Text = text, FontSize = NotaType.KnobLabel, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontWeight = primary ? FontWeight.Medium : FontWeight.Normal,
        };
        Control content = tb;
        Glyph? icon = null;
        if (glyph is { } gk)
        {
            icon = new Glyph(gk, 9) { VerticalAlignment = VerticalAlignment.Center };
            content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Children = { icon, tb },
            };
        }
        var b = new Border
        {
            Height = 17, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Padding = width.HasValue ? new Thickness(0) : new Thickness(5, 0),
            HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
        if (width.HasValue) b.Width = width.Value;
        ToolTip.SetTip(b, tip);
        void Paint()
        {
            bool lit = on?.Invoke() ?? false, ok = enabled?.Invoke() ?? true;
            b.Background = lit ? NotaPalette.AccentSoft : NotaPalette.SurfaceRaised;
            b.BorderBrush = lit ? NotaPalette.BorderBrass : primary && ok ? BorderStrong : BorderDef;
            var fg = !ok ? TextDisabled : lit ? AccentBright : NotaPalette.TextStrong;
            tb.Foreground = fg;
            if (icon is not null) icon.Foreground = fg;
            b.Cursor = ok ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        }
        b.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed || !(enabled?.Invoke() ?? true)) return;
            click();
            Paint();
            e.Handled = true;
        };
        _repaints.Add(Paint);
        Paint();
        return b;
    }

    private static Border StepBtn(GlyphKind g, Action click, string tip)
    {
        var b = new Border
        {
            Width = 14, Height = 17, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            BorderBrush = BorderDef, Background = NotaPalette.SurfaceRaised,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Glyph(g, 7)
            {
                Foreground = NotaPalette.TextStrong,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        ToolTip.SetTip(b, tip);
        b.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return;
            click();
            e.Handled = true;
        };
        return b;
    }

    private void RepaintAll()
    {
        foreach (var r in _repaints) r();
    }

    public void UpdateFromEngine(bool? reverse = null, double? playhead = null, bool force = false)
    {
        if (playhead is double play) _wave.SetPlayhead(play);
        if (reverse is bool rev && rev != _reverseOn)
        {
            _syncing = true;
            _reverseOn = rev;
            RepaintAll();
            _syncing = false;
        }
        var nextWin = _window();
        bool boundsChanged = (_start, _end) != nextWin;
        if (_edgeDragging && boundsChanged && _program.Enabled && _methodIdx is 1 or 2 && _resliceGrid is not null)
        {
            _resliceGrid(nextWin.Start, nextWin.End, false);
            return;
        }
        if (!force && !boundsChanged && ++_tick % 8 != 0) return;
        var state = _access.State();
        bool stateChanged = !_state.AsSpan().SequenceEqual(state);
        if (!force && !boundsChanged && !stateChanged) return;
        var prevProgram = _program;
        _state = state;
        _program = SamplerSliceProgram.Read(state);
        ShowProgram();
        if (_initialized && boundsChanged && !_edgeDragging && prevProgram.StructuralEquals(_program))
        {
            if (_program.Enabled && _methodIdx != 3) _resliceWindow?.Invoke();
            else if (!_program.Enabled) _resliceOnEnable = true;
        }
    }

    private void ShowProgram()
    {
        (_start, _end) = _window();
        _regions = _program.Slices(_start, _end);
        _syncing = true;
        _syncSlice();
        _syncPlayback();
        _syncGate();
        _syncSliceLoop();
        _syncWarp();
        if (!_bpmDragging)
        {
            bool hasBpm = _program.Bpm > 0;
            _bpm.IsVisible = hasBpm;
            _bpmUnknown.IsVisible = !hasBpm;
            if (hasBpm) _bpm.Value = _program.Bpm;
        }
        if (!_formantDragging && Math.Abs(_formant.Value - _program.FormantShift) > 1e-4)
            _formant.Value = _program.FormantShift;
        if (!_fadeInKnob.Dragging && Math.Abs(_fadeInKnob.Value - _program.FadeInSec / 0.5) > 1e-4)
        {
            _fadeInKnob.Value = _program.FadeInSec / 0.5;
            _fadeInVal.Text = NotaNum.Time(_program.FadeInSec);
        }
        if (!_fadeOutKnob.Dragging && Math.Abs(_fadeOutKnob.Value - _program.FadeOutSec / 0.5) > 1e-4)
        {
            _fadeOutKnob.Value = _program.FadeOutSec / 0.5;
            _fadeOutVal.Text = NotaNum.Time(_program.FadeOutSec);
        }
        _noteText.Text = SamplerModel.NoteName(_program.FirstNote);
        _syncing = false;

        bool warped = _program.Playback != SamplerPlayback.Repitch;
        _warpBar.IsVisible = warped;
        Inactive.Set(_formantBox, _program.WarpMode != SamplerWarpMode.ComplexPro, interactive: true);
        _warpInfo.Text = warped && !_program.Enabled
            ? (_program.WarpMarkers.Count > 0 ? Loc.Plural("device.sampler.warp_markers_count", _program.WarpMarkers.Count) : Loc.T("device.sampler.warp_hint"))
            : "";

        _wave.IsVisible = _program.Enabled;
        _classicWave.IsVisible = !_program.Enabled;
        _sliceControls.IsVisible = _program.Enabled;
        _classicControls.IsVisible = !_program.Enabled;
        _showLoop(CanLoop);
        _midiBtn.IsVisible = _access.CanCreateMidi;
        _rackBtn.IsVisible = _access.CanCreateMidi;
        _wave.Set(_start, _end, _regions, _program.Cuts, _selected);
        RepaintAll();

        StatusText = _message.Length > 0 ? _message
            : _program.Enabled && _regions.Length > 0
                ? $"{Loc.Plural("device.sampler.slices_count", _regions.Length)} · {SamplerModel.NoteName(_regions[0].Note)}–{SamplerModel.NoteName(_regions[^1].Note)}"
                    + (_program.Bpm > 0 ? $" · {NotaNum.Str(_program.Bpm, "0.#")} {Loc.T("device.sampler.bpm")}" : "")
                : _program.Playback != SamplerPlayback.Repitch
                    ? (_program.Playback == SamplerPlayback.Sync ? Loc.T("device.sampler.sync") : Loc.T("device.sampler.stretch"))
                        + (_program.Bpm > 0 ? $" · {NotaNum.Str(_program.Bpm, "0.#")} {Loc.T("device.sampler.bpm")}" : "")
                    : "";
        _statusChanged();
    }
}
