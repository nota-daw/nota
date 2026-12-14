// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A custom device's editor (specs/127 T100, T101): one window per device, opened from the
// card's Edit or its right-click menu and brought forward when it is open. Names complete
// as they are typed (the library, the script's parameters, the entry points). The header names the track and device and
// holds Apply (Ctrl+S); the script below is checked as the user types (the compiler, then the
// engine's verifier) and the first problem is marked on its line and said under the editor.
// Apply is one undo step ("Edit custom device"). Unapplied text is kept per device while Nota
// runs, so closing the window loses nothing. The window closes when its device goes away.
// A Custom MIDI effect (step 5) opens the same window on the track's MIDI chain, a Custom
// instrument (step 6) on the track's instrument (chain 0, device −1).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;
using Nota.App.Scripting;
using Nota.Scripting.Devices;
using Nota.Scripting.Dsp;

namespace Nota.App.CustomDevices;

internal sealed class DeviceEditorWindow : NotaWindow
{
    private static readonly Dictionary<(int Track, long Device), DeviceEditorWindow> Open = new();
    private readonly int _chain;
    private static readonly Dictionary<(int Track, long Device), string> Drafts = new();

    private readonly CustomDeviceService _svc;
    private readonly Nota.Engine.CustomDevices _custom;
    private readonly Nota.Engine.TrackCollection _tracks;
    private readonly int _track;
    private int _device;
    private readonly long _id;
    private readonly Action _applied;
    private readonly CodeEditor _code = new();
    private readonly TextBlock _problem = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _state = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _apply;
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string _appliedText;
    private readonly Border _draftBar;
    private readonly TextBlock _draftText = new() { FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private bool _ok = true;
    private readonly TextBlock _cpuText = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _cpu;
    private readonly TextBlock _kindText = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary };

    // The kind, and an instrument's voices as its applied script asks for them.
    private void UpdateKind() => _kindText.Text = Midi ? Loc.T("custom.editor.kind_midi")
        : Instrument ? Loc.F("custom.editor.kind_instrument", _svc.ProgramOf(_track, _device, _chain)?.Voices ?? 0)
        : Loc.T("custom.editor.kind");

    /// <summary>Open the editor for a custom device, or bring its window forward.</summary>
    public static void Show(CustomDeviceService svc, Nota.Engine.CustomDevices custom, Nota.Engine.TrackCollection tracks, int trackId, int deviceIndex, Window? owner, Action applied, int chain = 0)
    {
        long id = IdOf(tracks.FindById(trackId)?.Devices, deviceIndex, chain);
        var key = (trackId, id);
        if (Open.TryGetValue(key, out var w)) { w.Activate(); return; }
        w = new DeviceEditorWindow(svc, custom, tracks, trackId, deviceIndex, applied, chain);
        Open[key] = w;
        w.Closed += (_, _) => Open.Remove(key);
        if (owner is not null) w.Show(owner); else w.Show();
    }

    // A device's identity on its chain; a MIDI effect's carries the top bit so the two never
    // meet; a track's instrument is −1 (it has one) while it is a Custom instrument.
    private static long IdOf(Nota.Engine.DeviceChain? devices, int index, int chain)
    {
        if (devices is null) return 0;
        if (CustomDeviceService.KindAt(index, chain) == 2) return devices.InstrumentKind == CustomDeviceService.InstrumentKind ? -1 : 0;
        if (chain != CustomDeviceService.MidiChain) return devices.GetAudioEffectId(index);
        return index >= 0 && index < devices.MidiEffectCount ? (long)(devices.GetMidiEffectIdentity(index) | (1UL << 63)) : 0;
    }

    private static string NameOf(Nota.Engine.DeviceChain? devices, int index, int chain) => devices is null ? ""
        : chain == CustomDeviceService.MidiChain ? devices.GetMidiEffectName(index) : devices.GetAudioEffectName(index);

    private bool Midi => _chain == CustomDeviceService.MidiChain;
    private bool Instrument => CustomDeviceService.KindAt(_device, _chain) == 2;
    private bool Audio => !Midi && !Instrument;

    private DeviceEditorWindow(CustomDeviceService svc, Nota.Engine.CustomDevices custom, Nota.Engine.TrackCollection tracks, int trackId, int deviceIndex, Action applied, int chain)
    {
        _chain = chain;
        _svc = svc;
        _custom = custom;
        _tracks = tracks;
        _track = trackId;
        _device = deviceIndex;
        var track = tracks.FindById(trackId);
        _id = IdOf(track?.Devices, deviceIndex, chain);
        _applied = applied;
        _appliedText = svc.SourceOf(trackId, deviceIndex, chain)
            ?? (Midi ? CustomDeviceService.MidiStarterScript
                : Instrument ? CustomDeviceService.InstrumentStarterScript : CustomDeviceService.StarterScript);
        Title = Loc.F("custom.editor.title", track?.Name ?? "", NameOf(track?.Devices, deviceIndex, chain));
        Width = 760;
        Height = 620;
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.Panel;

        // ---- header ----------------------------------------------------------------------------
        var name = new TextBlock
        {
            Text = Loc.F("custom.editor.heading", track?.Name ?? "", NameOf(track?.Devices, deviceIndex, chain)),
            FontSize = NotaType.Body, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
        };
        var tag = new Border
        {
            Background = NotaPalette.Well, CornerRadius = NotaRadius.Cell, Padding = new Thickness(6, 1), Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Child = _kindText,
        };
        UpdateKind();
        _apply = new Button { Content = Loc.T("custom.editor.apply"), Classes = { "primary" } };
        ToolTip.SetTip(_apply, Loc.T("custom.editor.apply_tip"));
        _apply.Click += (_, _) => Apply();
        var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, tag, _state } };
        // The share of each block this script takes while it plays (T100); it turns Warning
        // past half a block and Danger when the audio is about to drop out.
        _cpu = new Border
        {
            Background = NotaPalette.Well, CornerRadius = NotaRadius.Cell, Padding = new Thickness(6, 1), Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center, Child = _cpuText,
        };
        ToolTip.SetTip(_cpu, Loc.T("custom.editor.cpu_tip"));
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _cpu, _apply } };
        var headGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { left, right } };
        Grid.SetColumn(right, 1);
        var head = new Border { Padding = new Thickness(10, 7), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = headGrid };

        // ---- the Assistant's draft: shown, never run until applied ---------------------------------
        var load = new Button { Content = Loc.T("custom.editor.draft_load"), Classes = { "ghost" } };
        load.Click += (_, _) => { if (Locate() && _svc.DraftOf(_track, _device, _chain) is { } d) _code.Load(d.Source, readOnly: false); };
        var discard = new Button { Content = Loc.T("scripts.draft.discard"), Classes = { "ghost" } };
        discard.Click += (_, _) => { if (!Locate()) return; _svc.DiscardDraft(_track, _device, _chain); UpdateDraft(); };
        var draftButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { discard, load } };
        var draftGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var glyph = new Glyph { Kind = GlyphKind.Assistant, Width = 14, Height = 14, Foreground = NotaPalette.AccentBright, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_draftText, 1);
        Grid.SetColumn(draftButtons, 2);
        draftGrid.Children.Add(glyph);
        draftGrid.Children.Add(_draftText);
        draftGrid.Children.Add(draftButtons);
        _draftBar = new Border { Background = NotaPalette.AccentSoft, Padding = new Thickness(10, 5), Child = draftGrid, IsVisible = false };

        var foot = new Border { Padding = new Thickness(10, 6), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _problem };

        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(head);
        DockPanel.SetDock(_draftBar, Dock.Top);
        root.Children.Add(_draftBar);
        root.Children.Add(foot);
        root.Children.Add(_code);
        Content = root;

        _code.Completions = Completions;
        _code.Load(Drafts.GetValueOrDefault((_track, _id)) ?? _appliedText, readOnly: false);
        _code.TextChanged += (_, _) =>
        {
            Drafts[(_track, _id)] = _code.Text;
            _check.Stop();
            _check.Start();
            UpdateState();
        };
        _check.Tick += (_, _) => { _check.Stop(); Check(); };
        _follow.Tick += (_, _) => Follow();
        _follow.Start();
        // The Assistant's "this device" follows the editor in front (research R21).
        // The Assistant edits audio effects only for now; another editor leaves its focus alone.
        Activated += (_, _) => { if (Audio) AssistantFocus.Device = (_track, _device); };
        Closed += (_, _) =>
        {
            _check.Stop();
            _follow.Stop();
            if (Audio && AssistantFocus.Device == (_track, _device)) AssistantFocus.Device = null;
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.S && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            {
                Apply();
                e.Handled = true;
            }
        };
        Check();
        UpdateState();
        UpdateDraft();
        UpdateCpu();
    }

    // What the editor offers: the DSP library, the script's own parameters (from the last text
    // that compiled), the numbers every script can read, the entry points and parameter kinds.
    private IReadOnlyList<CompletionItem>? _lastParams;

    private IReadOnlyList<CompletionItem> Completions(string text)
    {
        var all = new List<CompletionItem>();
        foreach (var f in _svc.LibraryOfKind(CustomDeviceService.KindAt(_device, _chain)).All)
            all.Add(new(f.Name, f.Name + "(" + string.Join(", ", f.Args.Select(a => a.Default is { } d ? a.Name + " = " + d.ToString("0.###") : a.Name)) + ")  " + f.Description));
        foreach (var (name, b) in DspIntrinsics.Builtins) all.Add(new(name, name + "(" + b.Args + ")"));
        foreach (var name in DspIntrinsics.Constants.Keys.Concat(DspIntrinsics.Globals.Keys)) all.Add(new(name, Loc.T("custom.editor.complete_value")));
        string[] parts = Midi ? ["onNote", "onNoteOff", "onTick", "init", "params", "card"]
            : Instrument ? ["voices", "voice", "noteOn", "noteOff", "process", "init", "params", "card"]
            : ["process", "block", "init", "params", "card", "latency"];
        foreach (var name in parts) all.Add(new(name, Loc.T("custom.editor.complete_part")));
        if (Midi)
            foreach (var name in new[] { "send", "noteOn", "noteOff", "beats", "pitch", "velocity", "channel", "at", "id" })
                all.Add(new(name, Loc.T("custom.editor.complete_event")));
        if (Instrument)
            foreach (var name in new[] { "note", "pitch", "hz", "velocity", "gate", "pressure", "slide", "sample", "play", "read", "length", "rate" })
                all.Add(new(name, Loc.T("custom.editor.complete_voice")));
        foreach (var name in new[] { "percent", "db", "hz", "ms", "cents", "noteValue", "number", "int", "choice", "toggle" })
            all.Add(new(name, Loc.T("custom.editor.complete_param_kind")));
        if (_svc.Compile(text).Program is { } p)
            _lastParams = p.Params.Select(x => new CompletionItem(x.Name, Loc.F("custom.editor.complete_param", x.Unit))).ToList();
        if (_lastParams is not null) all.AddRange(_lastParams);
        return all;
    }

    private void UpdateDraft()
    {
        var d = _svc.DraftOf(_track, _device, _chain);
        _draftBar.IsVisible = d is not null;
        if (d is not null)
            _draftText.Text = d.Request.Length > 0 ? Loc.F("custom.editor.draft_for", d.Request) : Loc.T("custom.editor.draft");
    }

    // The script as typed: the first problem, on its line.
    private void Check()
    {
        var errors = _svc.Check(_code.Text);
        _ok = errors.Count == 0;
        if (errors.FirstOrDefault() is { } first)
        {
            _code.ErrorLine = first.Line;
            _problem.Foreground = NotaPalette.Danger;
            _problem.Text = first.ToString();
        }
        else
        {
            _code.ErrorLine = null;
            _problem.Foreground = NotaPalette.TextTertiary;
            _problem.Text = Loc.T("custom.editor.ok");
        }
        UpdateState();
    }

    private void Apply()
    {
        if (!Locate()) { Close(); return; }
        var result = _svc.Apply(_track, _device, _code.Text, chain: _chain);
        if (!result.Ok)
        {
            Check();
            return;
        }
        _appliedText = _code.Text;
        Drafts.Remove((_track, _id));
        UpdateKind();
        UpdateState();
        _applied();
    }

    private void UpdateCpu()
    {
        float load = _custom.GetLoad(_track, _device, _chain);
        _cpu.IsVisible = load >= 0;
        if (load < 0) return;
        string pct = load is > 0 and < 0.01f ? "<" + NotaNum.Pct(0.01) : NotaNum.Pct(load);
        _cpuText.Text = Loc.F("custom.editor.cpu", pct);
        _cpuText.Foreground = load >= 0.9f ? NotaPalette.Danger : load >= 0.5f ? NotaPalette.Warning : NotaPalette.TextSecondary;
    }

    private void UpdateState()
    {
        bool changed = _code.Text != _appliedText;
        _apply.IsEnabled = changed && _ok;
        _state.Text = changed ? Loc.T("custom.editor.unapplied") : Loc.T("custom.editor.applied");
    }

    private bool Locate()
    {
        if (_id == 0 || _tracks.FindById(_track)?.Devices is not { } devices) return false;
        if (Instrument) return IdOf(devices, _device, _chain) == _id;
        int count = Midi ? devices.MidiEffectCount : devices.AudioEffectCount;
        if (_device < count && IdOf(devices, _device, _chain) == _id) return true;
        for (int i = 0; i < count; i++)
        {
            if (IdOf(devices, i, _chain) != _id) continue;
            if (IsActive && Audio) AssistantFocus.Device = (_track, i);
            _device = i;
            return true;
        }
        return false;
    }

    // The device went away (deleted, the project closed): the window goes with it. An undo that
    // brought back another script shows that script when nothing is typed over it.
    private void Follow()
    {
        if (!Locate())
        {
            Drafts.Remove((_track, _id));
            Close();
            return;
        }
        UpdateDraft();
        UpdateCpu();
        if (_svc.SourceOf(_track, _device, _chain) is { } now && now != _appliedText)
        {
            bool clean = _code.Text == _appliedText;
            _appliedText = now;
            if (clean) _code.Load(now, readOnly: false);
            UpdateState();
        }
    }
}
