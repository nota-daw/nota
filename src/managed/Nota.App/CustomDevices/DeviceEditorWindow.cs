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
// Code, Patch and Card (step 7, mockups/device-editor.html): the same device written, drawn, and
// its card laid out. A patch-built device shows its lowered code read-only in Code (Convert to
// code makes that the source); a code-written one shows in Patch as one script box. The toolbar
// holds the patch's own tools (undo, redo, start a patch, convert) while Patch or Card shows.
// Whichever is shown, Apply applies the one source.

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
using Nota.Application.Patches;

namespace Nota.App.CustomDevices;

internal sealed class DeviceEditorWindow : NotaWindow
{
    private static readonly Dictionary<(int Track, long Device), DeviceEditorWindow> Open = new();
    private readonly int _chain;
    private static readonly Dictionary<(int Track, long Device), string> Drafts = new();

    private readonly ICustomDeviceEditing _svc;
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
    private string? _patch;                 // the source when it is a patch; the code editor then shows its lowered code
    private readonly DevicePatchView _patchView;
    private readonly Action<int> _showView;
    private readonly ContentControl _tools;

    // The source being edited: the patch, or the code as typed.
    private string Working => _patch ?? _code.Text;

    // The kind, and an instrument's voices as its applied script asks for them.
    private void UpdateKind() => _kindText.Text = Midi ? Loc.T("custom.editor.kind_midi")
        : Instrument ? Loc.F("custom.editor.kind_instrument", _svc.VoicesOf(_track, _device, _chain))
        : Loc.T("custom.editor.kind");

    /// <summary>Open the editor for a custom device, or bring its window forward.</summary>
    public static void Show(ICustomDeviceEditing svc, Nota.Engine.CustomDevices custom, Nota.Engine.TrackCollection tracks, int trackId, int deviceIndex, Window? owner, Action applied, int chain = 0)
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
        if (CustomDeviceKinds.KindAt(index, chain) == 2) return devices.InstrumentKind == CustomDeviceKinds.Instrument ? -1 : 0;
        if (chain != CustomDeviceKinds.MidiChain) return devices.GetAudioEffectId(index);
        return index >= 0 && index < devices.MidiEffectCount ? (long)(devices.GetMidiEffectIdentity(index) | (1UL << 63)) : 0;
    }

    private static string NameOf(Nota.Engine.DeviceChain? devices, int index, int chain) => devices is null ? ""
        : chain == CustomDeviceKinds.MidiChain ? devices.GetMidiEffectName(index) : devices.GetAudioEffectName(index);

    private bool Midi => _chain == CustomDeviceKinds.MidiChain;
    private bool Instrument => CustomDeviceKinds.KindAt(_device, _chain) == 2;
    private bool Audio => !Midi && !Instrument;

    private DeviceEditorWindow(ICustomDeviceEditing svc, Nota.Engine.CustomDevices custom, Nota.Engine.TrackCollection tracks, int trackId, int deviceIndex, Action applied, int chain)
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
        _appliedText = svc.SourceOf(trackId, deviceIndex, chain) ?? svc.StarterScript(deviceIndex, chain);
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
        var views = ClipEditorKit.Segments([Loc.T("custom.editor.code"), Loc.T("custom.editor.patch"), Loc.T("custom.editor.card")], 0, ShowView, out _showView);
        views.VerticalAlignment = VerticalAlignment.Center;
        views.HorizontalAlignment = HorizontalAlignment.Center;
        _tools = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _tools, _cpu, _apply } };
        var headGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Children = { left, views, right } };
        Grid.SetColumn(views, 1);
        Grid.SetColumn(right, 2);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        var head = new Border { Padding = new Thickness(10, 7), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = headGrid };

        // ---- the Assistant's draft: shown, never run until applied ---------------------------------
        var load = new Button { Content = Loc.T("custom.editor.draft_load"), Classes = { "ghost" } };
        load.Click += (_, _) => { if (Locate() && _svc.DraftOf(_track, _device, _chain) is { } d) SetWorking(d.Source); };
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
        int kind = Midi ? 1 : Instrument ? 2 : 0;
        string deviceName = NameOf(track?.Devices, deviceIndex, chain);
        _patchView = new DevicePatchView(kind, svc.PatchCatalog(deviceIndex, chain), deviceName, () => Working, SetWorking,
            source => svc.ScriptAsPatch(source, deviceIndex, chain, deviceName), svc.PatchCode) { IsVisible = false };
        _patchView.ConvertToCode += text => { SetWorking(text); ShowView(0); };
        _tools.Content = _patchView.Tools;
        _tools.IsVisible = false;
        // One cell for both views: a DockPanel would dock all but its last child to the left,
        // sized to its content, so the code would narrow to its longest line on screen.
        root.Children.Add(new Panel { Children = { _code, _patchView } });
        SetBody(root);   // under the shared title bar: Content would replace it and run under the window buttons

        _code.Completions = Completions;
        SetWorking(Drafts.GetValueOrDefault((_track, _id)) ?? _appliedText, reload: false);
        _patchView.SetBaseline(_appliedText);
        if (_patch is not null) ShowView(1);
        _code.TextChanged += (_, _) =>
        {
            if (_patch is not null) return;   // the lowered code of a patch, shown, not typed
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
        var all = _svc.Completions(_device, _chain).Select(c => new CompletionItem(c.Name, c.Detail)).ToList();
        if (_svc.ParamCompletions(text) is { } now) _lastParams = now.Select(c => new CompletionItem(c.Name, c.Detail)).ToList();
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
    private void Check() => Show(_svc.Check(Working));

    private void ShowView(int index)
    {
        _showView(index);   // repaints the switch; a click on it has already done so
        _patchView.IsVisible = index >= 1;
        _code.IsVisible = index == 0;
        _tools.IsVisible = index >= 1;
        if (index >= 1 && Width < 1180) Width = 1180;
        if (index >= 1 && Height < 680) Height = 680;
        if (index >= 1)
        {
            _patchView.CardMode = index == 2;
            _patchView.Reload();
        }
    }

    // Make text the source being edited: a patch shows on the board and as read-only code; a
    // script in the code editor (and as one script box).
    private void SetWorking(string text) => SetWorking(text, reload: true);

    private void SetWorking(string text, bool reload)
    {
        if (PatchDocument.Looks(text))
        {
            _patch = text;
            _code.Load(_svc.PatchCode(text) ?? "", readOnly: true);
        }
        else
        {
            _patch = null;
            if (_code.Text != text || _code.IsReadOnly) _code.Load(text, readOnly: false);   // converted code is typed in
        }
        Drafts[(_track, _id)] = text;
        if (reload) _patchView.Reload();
        _check.Stop();
        _check.Start();
        UpdateState();
    }

    // The first problem, on its line; none: the script is fine.
    private void Show(IReadOnlyList<CustomScriptProblem> errors)
    {
        _ok = errors.Count == 0;
        if (errors.FirstOrDefault() is { } first)
        {
            _code.ErrorLine = first.Line > 0 && first.Block is null ? first.Line : null;
            _problem.Foreground = NotaPalette.Danger;
            _problem.Text = first.Text;
        }
        else
        {
            _code.ErrorLine = null;
            _problem.Foreground = NotaPalette.TextTertiary;
            _problem.Text = Loc.T("custom.editor.ok");
        }
        _patchView.SetProblems(errors);
        UpdateState();
    }

    private void Apply()
    {
        if (!Locate()) { Close(); return; }
        // Why it did not take, even when the script itself is fine (made for another kind of device).
        if (_svc.Apply(_track, _device, Working, checkpoint: true, _chain) is { Count: > 0 } problems)
        {
            Show(problems);
            UpdateState();
            return;
        }
        _appliedText = Working;
        _patchView.SetBaseline(_appliedText);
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
        bool changed = Working != _appliedText;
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
            bool clean = Working == _appliedText;
            _appliedText = now;
            _patchView.SetBaseline(now);
            if (clean) SetWorking(now);
            UpdateState();
        }
    }
}
