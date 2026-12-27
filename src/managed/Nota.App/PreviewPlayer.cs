// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The auditioner pinned under the browser ("Nota Preview Player", strip 1a). It plays the
// selected sample (Files) or the selected preset / built-in device (Instr, FX, MIDI, Presets):
// the name and format, the real waveform in a well (click = seek, hover = time tag, a brass
// playhead while it plays) or — WAVE / SPEC in the well's corner — a live spectrum of what
// the preview voice is playing, then Play/Stop, the time readout, the effect source (FX
// presets only), Loop, Auto (selecting plays it) and a preview-volume fader (⌥-click
// types a level, double-click = 0 dB). A sample's waveform is decoded off the UI thread through the engine's background
// import. A preset is rendered OFFLINE: IPresetAudition plans a phrase that suits it, a
// worker builds and renders a standalone rig (see AuditionRig), and the engine keeps the
// result in its audition cache; the row below the selection is then pre-rendered, so
// arrowing down a list plays at once. Playback is the engine's audition voice, polled for
// its playhead while live. Auto / Loop / volume / source / view persist in Settings. In a
// narrow browser the strip sheds by need (see Adapt): Auto drops its label, the total time
// goes (the meta line carries it), the fader folds into a speaker that pops it up, then
// Loop, then the time readout.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using File = System.IO.File;
using BinaryReader = System.IO.BinaryReader;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Presentation;
using Nota.Application.Localization;

using EnginePreview = Nota.Engine.Preview;

namespace Nota.App;

internal interface IWaveformDecoder : IDisposable
{
    AudioImportStatus GetStatus();
    int Step(long maxFrames);
    int ReadPeaks(float[] minMax, int maxPoints);
}

internal sealed class WaveformDecoder(AudioImport job) : IWaveformDecoder
{
    internal static IWaveformDecoder? Open(string path) =>
        AudioImport.Open(path) is { } import ? new WaveformDecoder(import) : null;

    public AudioImportStatus GetStatus() => job.GetStatus();
    public int Step(long maxFrames) => job.Step(maxFrames);
    public int ReadPeaks(float[] minMax, int maxPoints) => job.ReadPeaks(minMax, maxPoints);
    public void Dispose() => job.Dispose();
}

public sealed class PreviewPlayer : UserControl
{
    private const double DefaultVolume = 0.7;

    private readonly TextBlock _name, _meta, _timeNow, _timeTotal;
    private readonly PreviewWaveform _wave;
    private readonly Border _playBtn, _loopBtn, _autoBtn, _sourceBtn;
    private readonly Glyph _playGlyph, _stopGlyph, _loopIcon, _volWaves;
    private readonly Ellipse _autoDot;
    private readonly TextBlock _autoText, _sourceText;
    private readonly PreviewVolume _volume, _volumePop;
    private readonly Border _volIconBtn;
    private readonly StackPanel _time;
    private readonly Flyout _volFlyout;
    private string[] _metaParts = Array.Empty<string>();
    private bool _volCompact;
    private readonly DispatcherTimer _poll, _renderHint;

    private EnginePreview? _preview;
    private AudioIo? _audio;
    private ISettingsService? _settings;
    private IPresetAudition? _audition;
    private BrowserItem? _item;           // the sample, or the preset / device row
    private AuditionPlan? _plan;          // set when _item is a preset / device that can render
    private BrowserItem? _next;           // the row below the selection: pre-rendered
    private string? _samplePath;          // the Files tab's last sample — an effect's Sample source
    private string _fxTrack = AuditionTrackIds.Auto;
    private double _duration;             // seconds; 0 until the header is read / the render lands
    private double _pos;                  // seconds into the file
    private bool _playing, _loop, _spectrum;
    // Auto has two settings: Files (samples, on by default) and the device tabs (presets, off
    // by default). The chip shows the one of the tab the browser is on.
    private bool _autoFiles = true, _autoPresets, _filesContext = true;
    private bool _auto => _filesContext ? _autoFiles : _autoPresets;
    private int _loadGen;
    internal Func<string, IWaveformDecoder?>? OpenDecoder { get; set; }

    // Decoded overviews by path (samples) or audition key (presets), so arrowing back through
    // a list doesn't re-decode or re-render.
    private readonly Dictionary<string, FileInfoCache> _cache = new(StringComparer.Ordinal);
    private readonly Queue<string> _cacheOrder = new();
    private const int CacheMax = 64;
    private const int PeakPoints = 512;

    // Meta is the format line split in parts, most important first (length, rate, depth, channels).
    private sealed record FileInfoCache(double Duration, string[] Meta, float[]? Peaks);

    // The one render in flight (the selection's, or a prefetch of the row below it).
    private sealed class RenderJob(AuditionPlan plan, bool prefetch)
    {
        public AuditionPlan Plan { get; } = plan;
        public bool Prefetch { get; set; } = prefetch;
        private AuditionRig? _rig;
        private volatile bool _cancelled;
        public bool Cancelled => _cancelled;
        public void Attach(AuditionRig rig) { lock (this) { _rig = rig; if (_cancelled) rig.Cancel(); } }
        public void Cancel() { lock (this) { _cancelled = true; _rig?.Cancel(); } }
    }
    private RenderJob? _job;
    private readonly List<Task> _previewWork = new();
    private string? _playWhenReady;       // audition key to start once its render lands

    /// <summary>It is the one playing through the engine's audition voice.</summary>
    public bool IsPlaying => _playing;

    /// <summary>Audition failed or started — for the status line.</summary>
    public event Action<string>? StatusChanged;

    public PreviewPlayer()
    {
        // Row 1: name · format.
        _name = new TextBlock
        {
            Text = "—", FontSize = 11, FontWeight = FontWeight.SemiBold,
            Foreground = NotaPalette.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        _meta = new TextBlock
        {
            FontSize = 8.5, FontFamily = NotaFonts.UiFamily, Foreground = NotaPalette.TextTertiary,
            Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Bottom,
        };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(_name);
        Grid.SetColumn(_meta, 1);
        head.Children.Add(_meta);

        // Row 2: the waveform / spectrum well.
        _wave = new PreviewWaveform { Height = 46 };
        _wave.SeekRequested += f => { if (_item is not null && _duration > 0) Play(f * _duration); };
        _wave.ViewToggled += () => SetSpectrum(!_spectrum, persist: true);

        // Row 3: transport.
        _playGlyph = new Glyph(GlyphKind.Play, 11);
        _stopGlyph = new Glyph(GlyphKind.Stop, 8) { Foreground = NotaPalette.TextOnAccent, IsVisible = false };
        _playBtn = Chip(new Panel { Children = { _playGlyph, _stopGlyph } }, 28, 28, 5);
        ToolTip.SetTip(_playBtn, Loc.T("common.play_stop"));
        _playBtn.PointerPressed += (_, e) => { if (IsLeft(e)) { Toggle(); e.Handled = true; } };

        _timeNow = new TextBlock { FontSize = 9, FontFamily = NotaFonts.ValuesFamily, VerticalAlignment = VerticalAlignment.Center };
        _timeTotal = new TextBlock { FontSize = 9, FontFamily = NotaFonts.ValuesFamily, Foreground = NotaPalette.TextDisabled, VerticalAlignment = VerticalAlignment.Center };
        var time = _time = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3, Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Children = { _timeNow, _timeTotal },
        };

        // Effect presets: what they are heard through (Beat / Keys / Loop / the Files sample).
        _sourceText = new TextBlock
        {
            FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var caret = new Glyph(GlyphKind.CaretDown, 9) { Foreground = NotaPalette.TextTertiary };
        _sourceBtn = Chip(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
            Children = { _sourceText, caret },
        }, double.NaN, 22, 4);
        _sourceBtn.Padding = new Thickness(7, 0);
        _sourceBtn.BorderBrush = NotaPalette.BorderDefault;
        _sourceBtn.Margin = new Thickness(0, 0, 6, 0);
        _sourceBtn.IsVisible = false;
        _sourceBtn.PointerPressed += (_, e) => { if (IsLeft(e)) { ShowSourceMenu(); e.Handled = true; } };
        // The wheel steps through the tracks without opening the menu (quick A / B).
        _sourceBtn.PointerWheelChanged += (_, e) => { StepTrack(e.Delta.Y < 0 ? 1 : -1); e.Handled = true; };

        _loopIcon = new Glyph(GlyphKind.Loop, 12);
        _loopBtn = Chip(_loopIcon, 22, 22, 4);
        ToolTip.SetTip(_loopBtn, Loc.T("common.loop"));
        _loopBtn.PointerPressed += (_, e) => { if (IsLeft(e)) { SetLoop(!_loop, persist: true); e.Handled = true; } };

        _autoDot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        _autoText = new TextBlock { Text = Loc.T("common.auto"), FontSize = 9, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _autoBtn = Chip(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
            Children = { _autoDot, _autoText },
        }, double.NaN, 22, 4);
        _autoBtn.Padding = new Thickness(7, 0);
        ToolTip.SetTip(_autoBtn, Loc.T("preview_player.auto_audition_play_on_select"));
        _autoBtn.PointerPressed += (_, e) => { if (IsLeft(e)) { SetAuto(!_auto, persist: true); e.Handled = true; } };

        var speaker = new Glyph(GlyphKind.Speaker, 12) { Foreground = NotaPalette.TextMuted };
        _volWaves = new Glyph(GlyphKind.SpeakerHigh, 12) { Foreground = NotaPalette.TextMuted };
        _volume = new PreviewVolume { Width = 46, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        _volume.ValueChanged += (v, done) => ApplyVolume(v, persist: done);
        // Folded (narrow browser) the speaker alone stays; a click pops the fader up.
        _volumePop = new PreviewVolume { Width = 110, Height = 16 };
        _volumePop.ValueChanged += (v, done) => ApplyVolume(v, persist: done);
        _volFlyout = new Flyout { Content = _volumePop, Placement = PlacementMode.Top };
        _volIconBtn = new Border
        {
            Width = 12, Height = 22, Background = Brushes.Transparent,
            Child = new Panel { Width = 12, Height = 12, Children = { speaker, _volWaves } },
        };
        _volIconBtn.PointerPressed += (_, e) =>
        {
            if (!_volCompact || !IsLeft(e)) return;
            _volFlyout.ShowAt(_volIconBtn);
            e.Handled = true;
        };
        var vol = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
            Children = { _volIconBtn, _volume },
        };
        _volumeBox = vol;

        var controls = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(_playBtn, Dock.Left);
        DockPanel.SetDock(time, Dock.Left);
        DockPanel.SetDock(vol, Dock.Right);
        DockPanel.SetDock(_autoBtn, Dock.Right);
        DockPanel.SetDock(_loopBtn, Dock.Right);
        DockPanel.SetDock(_sourceBtn, Dock.Right);
        _autoBtn.Margin = new Thickness(6, 0);
        controls.Children.Add(_playBtn);
        controls.Children.Add(time);
        controls.Children.Add(vol);
        controls.Children.Add(_autoBtn);
        controls.Children.Add(_loopBtn);
        controls.Children.Add(_sourceBtn);

        Content = new Border
        {
            Background = NotaPalette.SurfaceInset,
            BorderBrush = NotaPalette.BorderDefault,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(10),
            Child = new StackPanel { Spacing = 8, Children = { head, _wave, controls } },
        };

        SizeChanged += (_, _) => Adapt();

        _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _poll.Tick += (_, _) => Poll();
        // A slow render (a long tail, a generative synth) says so; a quick one never flashes it.
        _renderHint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _renderHint.Tick += (_, _) =>
        {
            _renderHint.Stop();
            if (_plan is not null && _job is { Prefetch: false } && _job.Plan.Key == _plan.Key) _wave.Hint = Loc.T("preview_player.rendering");
        };

        SetLoop(false, persist: false);
        SetAuto(true, persist: false);
        ApplyVolume(DefaultVolume, persist: false);
        Refresh();
    }

    private readonly StackPanel _volumeBox;

    /// <summary>Wire the engine (playback, decode, render), the settings (Auto / Loop / volume /
    /// source / view) and the preset planner.</summary>
    public void Attach(EnginePreview preview, AudioIo audio, ISettingsService settings, IPresetAudition audition)
    {
        _preview = preview;
        OpenDecoder = WaveformDecoder.Open;
        _audio = audio;
        _settings = settings;
        _audition = audition;
        _autoFiles = settings.Current.BrowserPreviewAuto;
        _autoPresets = settings.Current.BrowserPresetPreviewAuto;
        SetAuto(_auto, persist: false);
        SetLoop(settings.Current.BrowserPreviewLoop, persist: false);
        ApplyVolume(Math.Clamp(settings.Current.BrowserPreviewVolume, 0, 1), persist: false);
        var track = settings.Current.BrowserPreviewFxTrack;
        _fxTrack = track == AuditionTrackIds.Sample || audition.Tracks.Any(t => t.Id == track) ? track : AuditionTrackIds.Auto;
        SetSpectrum(settings.Current.BrowserPreviewSpectrum, persist: false);
        // The Appearance → Waveform choice draws the well too, and follows it live (#107).
        ApplyWaveform();
        settings.Changed += ApplyWaveform;
    }

    private void ApplyWaveform()
    {
        if (_settings is { } settings)
            _wave.Style = (WaveformStyle)Math.Clamp(settings.Current.ArrangementWaveform, 0, 2);
    }

    internal async Task ShutdownAsync()
    {
        StopPlayback();
        _poll.Stop();
        _renderHint.Stop();
        _loadGen++;
        _job?.Cancel();
        _preview = null;
        OpenDecoder = null;
        _audio = null;
        if (_settings is { } settings) settings.Changed -= ApplyWaveform;
        await Task.WhenAll(_previewWork);
        _previewWork.Clear();
    }

    /// <summary>The browser selection moved. A sample loads its waveform, a preset or built-in
    /// device renders its audition (and plays, with Auto on); anything else empties the player
    /// and stops what it was playing. <paramref name="next"/> is the row below, pre-rendered.</summary>
    public void SetItem(BrowserItem? item, BrowserItem? next = null)
    {
        _next = next;
        var subject = SubjectOf(item);
        bool sample = item is { Kind: BrowserItemKind.Sample } && !string.IsNullOrEmpty(item.Path);
        if (!sample && subject is null) item = null;
        if (item is not null && _item is not null && item.Kind == _item.Kind && item.Path == _item.Path
            && item.BuiltinKind == _item.BuiltinKind) { Prefetch(); return; }

        bool wasPlaying = _playing;
        Interlocked.Increment(ref _loadGen); // folders and empty selection also retire the decoder
        _item = item;
        _plan = null;
        _pos = 0;
        _duration = 0;
        _metaParts = Array.Empty<string>();
        _wave.SetPeaks(null);
        _wave.Hint = null;
        _wave.ClearSpectrum();
        _playWhenReady = null;
        if (item is null)
        {
            if (wasPlaying) Stop();
            Refresh();
            return;
        }
        if (sample)
        {
            _samplePath = item.Path;
            LoadInfo(item.Path);
            if (_autoFiles) Play(0);
            else { if (wasPlaying) Stop(); Refresh(); }
            return;
        }
        Replan(play: _autoPresets, wasPlaying);
    }

    /// <summary>The play button: play the selection, or stop it. Mouse only — Space stays the transport's.</summary>
    public void Toggle()
    {
        if (_playing) Stop();
        else Play(0);
    }

    /// <summary>True when there is something to play (a sample or a renderable preset).</summary>
    public bool HasSample => _item is not null && (_plan is not null || _item.Kind == BrowserItemKind.Sample);

    /// <summary>Stops a preset audition (the row was just loaded onto a track).</summary>
    public void StopAudition()
    {
        if (_plan is not null && _playing) Stop();
        _playWhenReady = null;
    }

    /// <summary>Stops whatever is playing (the browser is hiding the player).</summary>
    public void StopPlayback()
    {
        _playWhenReady = null;
        if (_playing) Stop();
    }

    private static AuditionSubject? SubjectOf(BrowserItem? item) => item switch
    {
        { IsGroup: true } => null,
        { Kind: BrowserItemKind.Preset } => new AuditionSubject(AuditionSubjectKind.Preset, item.BuiltinKind, item.Path, item.Name),
        { IsBuiltinOrSoundFont: true } => new AuditionSubject(item.IsSoundFont ? AuditionSubjectKind.SoundFont : AuditionSubjectKind.Instrument, item.BuiltinKind, item.IsSoundFont ? item.SoundFontPath : "", item.Name),
        { Kind: BrowserItemKind.BuiltinEffect } => new AuditionSubject(AuditionSubjectKind.AudioEffect, item.BuiltinKind, "", item.Name),
        { Kind: BrowserItemKind.BuiltinMidiEffect } => new AuditionSubject(AuditionSubjectKind.MidiEffect, item.BuiltinKind, "", item.Name),
        _ => null,
    };

    // (Re)plans the preset / device row under the current source and renders or replays it.
    private void Replan(bool play, bool wasPlaying)
    {
        if (_item is null || _audition is null || SubjectOf(_item) is not { } subject) return;
        _plan = _audition.Plan(subject, _fxTrack, _samplePath, out var reason);
        if (_plan is null)
        {
            if (wasPlaying) Stop();
            if (_job is { } j) { j.Cancel(); _job = null; }
            _wave.Hint = reason;
            Refresh();
            return;
        }
        if (_cache.TryGetValue(_plan.Key, out var hit)) ShowInfo(hit);
        else _metaParts = AuditionMeta(_plan, 0);
        bool cached = _preview?.IsAuditionCached(_plan.Key) == true;
        if (cached && hit is not null)
        {
            if (play) Play(0);
            else { if (wasPlaying) Stop(); Refresh(); }
            Prefetch();
            return;
        }
        if (wasPlaying) Stop();   // the old sound must not run on under the new name
        StartRender(_plan, prefetch: false);
        if (play) _playWhenReady = _plan.Key;
        Refresh();
    }

    // --- playback -------------------------------------------------------------

    private void Play(double from)
    {
        if (_preview is null || _item is null) return;
        try
        {
            _preview.SetLoop(_loop);
            _preview.SetGain((float)(_volume.Value * _volume.Value));
            if (_plan is { } plan)
            {
                if (!_preview.PlayAudition(plan.Key, Math.Max(0, from)))
                {
                    // Not rendered yet (or dropped from the engine's cache): play when it lands.
                    _playWhenReady = plan.Key;
                    if (_job?.Plan.Key != plan.Key) StartRender(plan, prefetch: false);
                    else _job.Prefetch = false;
                    if (_playing) Stop();
                    Refresh();
                    return;
                }
            }
            else _preview.PlayFile(_item.Path, Math.Max(0, from));
            _playing = true;
            _pos = from;
            _poll.Start();
            StatusChanged?.Invoke(Loc.F("preview_player.previewing", _item.Name));
        }
        catch (Exception ex)
        {
            _playing = false;
            StatusChanged?.Invoke(Loc.F("preview_player.preview_failed", ex.Message));
        }
        Refresh();
    }

    private void Stop()
    {
        try { _preview?.Stop(); } catch { /* engine gone */ }
        _playing = false;
        _pos = 0;
        _poll.Stop();
        _wave.ClearSpectrum();
        Refresh();
    }

    private void Poll()
    {
        if (_preview is null || !_playing) { _poll.Stop(); return; }
        if (!_preview.IsPlaying)
        {
            // Ran off the end (or something else stopped the audition — a project load).
            _playing = false;
            _pos = 0;
            _poll.Stop();
            _wave.ClearSpectrum();
        }
        else
        {
            _pos = _preview.PositionSeconds;
            if (_spectrum && _audio is not null) _wave.FeedSpectrum(_preview, _audio.SampleRate);
        }
        Refresh();
    }

    private void SetLoop(bool on, bool persist)
    {
        _loop = on;
        try { _preview?.SetLoop(on); } catch { }
        _loopBtn.Background = on ? NotaPalette.Accent : Brushes.Transparent;
        _loopBtn.BorderBrush = on ? NotaPalette.Accent : NotaPalette.Seam;
        _loopIcon.Foreground = on ? NotaPalette.TextOnAccent : NotaPalette.TextTertiary;
        if (persist && _settings is not null) { _settings.Current.BrowserPreviewLoop = on; _settings.Save(); }
    }

    private void SetAuto(bool on, bool persist)
    {
        if (_filesContext) _autoFiles = on; else _autoPresets = on;
        _autoBtn.Background = on ? NotaPalette.Accent : Brushes.Transparent;
        _autoBtn.BorderBrush = on ? NotaPalette.Accent : NotaPalette.Seam;
        _autoDot.Fill = on ? NotaPalette.TextOnAccent : NotaPalette.BorderStrong;
        _autoText.Foreground = on ? NotaPalette.TextOnAccent : NotaPalette.TextMuted;
        ToolTip.SetTip(_autoBtn, _filesContext ? Loc.T("preview_player.auto_audition_play_a_sample") : Loc.T("preview_player.auto_audition_play_a_preset"));
        if (persist && _settings is not null)
        {
            if (_filesContext) _settings.Current.BrowserPreviewAuto = on;
            else _settings.Current.BrowserPresetPreviewAuto = on;
            _settings.Save();
        }
    }

    /// <summary>The browser switched tabs: Files (samples) or a device / preset tab — each
    /// keeps its own Auto.</summary>
    public void SetContext(bool files)
    {
        if (_filesContext == files) return;
        _filesContext = files;
        SetAuto(_auto, persist: false);
    }

    private void SetSpectrum(bool on, bool persist)
    {
        _spectrum = on;
        _wave.Spectrum = on;
        if (persist && _settings is not null) { _settings.Current.BrowserPreviewSpectrum = on; _settings.Save(); }
    }

    // v is the fader position; the gain is v² (so the travel reads roughly in dB).
    private void ApplyVolume(double v, bool persist)
    {
        v = Math.Clamp(v, 0, 1);
        _volume.Value = v;
        _volumePop.Value = v;
        try { _preview?.SetGain((float)(v * v)); } catch { }
        _volWaves.Kind = v <= 0.001 ? GlyphKind.SpeakerMute : v < 0.5 ? GlyphKind.SpeakerLow : GlyphKind.SpeakerHigh;
        var db = NotaNum.Db(v <= 0.001 ? double.NegativeInfinity : 40 * Math.Log10(v));
        ToolTip.SetTip(_volumeBox, Loc.F("preview_player.preview_volume_click_to_type", db, NotaNum.Thin));
        ToolTip.SetTip(_volumePop, Loc.F("preview_player.preview_volume_click_to_type", db, NotaNum.Thin));
        if (persist && _settings is not null) { _settings.Current.BrowserPreviewVolume = v; _settings.Save(); }
    }

    // --- effect source ------------------------------------------------------------

    // The track list the chip offers: every demo track, then the Files sample when there is one.
    private List<(string Id, string Name)> TrackChoices()
    {
        var l = new List<(string, string)>();
        if (_audition is not null) foreach (var t in _audition.Tracks) l.Add((t.Id, t.Name));
        if (_samplePath is not null) l.Add((AuditionTrackIds.Sample, System.IO.Path.GetFileNameWithoutExtension(_samplePath)));
        return l;
    }

    private void ShowSourceMenu()
    {
        if (_plan is not { IsEffect: true } || _audition is null) return;
        var flyout = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedRight };
        int kind = _item?.BuiltinKind ?? -1;
        string autoName = kind >= 0 ? _audition.Tracks.FirstOrDefault(t => t.Id == _audition.AutoTrack(kind))?.Name ?? "" : "";
        void Add(string label, string id, string? tip = null, bool enabled = true)
        {
            var mi = new MenuItem
            {
                Header = label, ToggleType = MenuItemToggleType.CheckBox, IsChecked = _fxTrack == id, IsEnabled = enabled,
            };
            if (tip is not null) ToolTip.SetTip(mi, tip);
            mi.Click += (_, _) => SetTrack(id);
            flyout.Items.Add(mi);
        }
        Add(autoName.Length > 0 ? Loc.F("preview_player.auto", autoName) : Loc.T("common.auto"), AuditionTrackIds.Auto, Loc.T("preview_player.picked_for_this_effect_drums"));
        string group = "";
        foreach (var t in _audition.Tracks)
        {
            if (t.Group != group)
            {
                flyout.Items.Add(new Separator());
                flyout.Items.Add(MenuKit.Caption(t.Group));
                group = t.Group;
            }
            Add(t.Name, t.Id, t.Blurb);
        }
        flyout.Items.Add(new Separator());
        Add(_samplePath is null ? Loc.T("preview_player.sample_pick_one_in_files") : Loc.F("preview_player.sample", System.IO.Path.GetFileNameWithoutExtension(_samplePath)),
            AuditionTrackIds.Sample, enabled: _samplePath is not null);
        flyout.ShowAt(_sourceBtn);
    }

    // Wheel over the chip: the next / previous track (from Auto, starting at what it resolved to).
    private void StepTrack(int dir)
    {
        if (_plan is not { IsEffect: true } plan) return;
        var list = TrackChoices();
        if (list.Count == 0) return;
        int i = list.FindIndex(c => c.Id == plan.TrackId);
        SetTrack(list[((i < 0 ? 0 : i + dir) % list.Count + list.Count) % list.Count].Id);
    }

    private void SetTrack(string id)
    {
        _fxTrack = id;
        if (_settings is not null) { _settings.Current.BrowserPreviewFxTrack = id; _settings.Save(); }
        if (_plan is not { IsEffect: true }) return;
        bool wasPlaying = _playing;
        _pos = 0;
        _duration = 0;
        _wave.SetPeaks(null);
        _wave.ClearSpectrum();
        // Changing the track is asking to hear it: play even with Auto off.
        Replan(play: true, wasPlaying);
    }

    private void Refresh()
    {
        bool has = HasSample;
        _name.Text = _item?.Name ?? "—";
        _playGlyph.IsVisible = !_playing;
        _stopGlyph.IsVisible = _playing;
        _playBtn.Background = _playing ? NotaPalette.Accent : NotaPalette.SurfaceRaised;
        _playBtn.BorderBrush = _playing ? NotaPalette.Accent : NotaPalette.BorderDefault;
        var glyph = _playing ? NotaPalette.TextOnAccent : has ? NotaPalette.TextPrimary : NotaPalette.TextDisabled;
        _playGlyph.Foreground = glyph;
        _playBtn.Cursor = has ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        _timeNow.Text = Fmt(_pos);
        _timeNow.Foreground = _playing ? NotaPalette.TextPrimary : NotaPalette.TextMuted;
        _timeTotal.Text = "/ " + Fmt(_duration);
        _wave.SetState(_duration, _pos, _playing);
        _sourceBtn.IsVisible = _plan is { IsEffect: true };
        if (_plan is { IsEffect: true } plan)
        {
            _sourceText.Text = plan.TrackId == AuditionTrackIds.Sample ? Loc.T("common.sample") : plan.TrackName;
            ToolTip.SetTip(_sourceBtn, Loc.F("preview_player.heard_through_click_to_pick", plan.TrackName + (_fxTrack == AuditionTrackIds.Auto ? Loc.T("preview_player.auto_for_this_effect") : "")));
        }
        Adapt();
    }

    // --- narrow widths ------------------------------------------------------------

    // Fits the strip to the browser's width, shedding by need. Header: the name wins and the
    // meta shortens ("0.50 s · 44.1k · 16-bit · M" → "0.50 s · 44.1k" → "0.50 s" → gone).
    // Controls, cheapest loss first: Auto's label (the lit dot still reads), the total time
    // (the meta line has it), the fader (folds into the speaker, which pops it up), Loop, then
    // the time readout. Play, Auto, the speaker and an effect's source always stay.
    private void Adapt()
    {
        double avail = Bounds.Width - 20;   // the strip's padding
        if (avail <= 0) return;

        // Header.
        double nameW = TextW(_name.Text ?? "", NotaFonts.SansSemiBold, 12);
        string meta = "";
        for (int n = _metaParts.Length; n >= 1; n--)
        {
            // A lone "unsupported" (or a full set) is all-or-nothing; the rest drops from the tail.
            if (n < _metaParts.Length && n > 2) continue;   // full, or length · rate, or length
            var m = string.Join(" · ", _metaParts, 0, n);
            if (nameW + 8 + TextW(m, NotaFonts.Measure, 9) <= avail) { meta = m; break; }
        }
        _meta.Text = meta;
        _meta.IsVisible = meta.Length > 0;

        // Controls.
        const double gap = 6, minMiddle = 8;
        double now = TextW(_timeNow.Text ?? "", NotaFonts.Measure, 10);
        double total = 3 + TextW(_timeTotal.Text ?? "", NotaFonts.Measure, 10);
        double autoFull = 2 + 7 + 6 + 5 + TextW(Loc.T("common.auto"), NotaFonts.SansSemiBold, 10) + 7, autoDot = 22;
        double volFull = 12 + 5 + 46, volIcon = 22, loop = 22 + gap;
        double source = _sourceBtn.IsVisible ? 2 + 14 + 5 + 6 + TextW(_sourceText.Text ?? "", NotaFonts.SansSemiBold, 10) + gap : 0;

        int level = 0;
        for (; level < 5; level++)
        {
            double left = 28 + gap + now + (level < 2 ? total : 0);
            double right = source + (level < 4 ? loop : 0) + gap + (level < 1 ? autoFull : autoDot) + gap + (level < 3 ? volFull : volIcon);
            if (left + minMiddle + right <= avail) break;
        }
        _autoText.IsVisible = level < 1;
        _autoBtn.Width = level < 1 ? double.NaN : autoDot;
        _autoBtn.Padding = level < 1 ? new Thickness(7, 0) : new Thickness(0);
        _timeTotal.IsVisible = level < 2;
        _volCompact = level >= 3;
        _volume.IsVisible = !_volCompact;
        _volIconBtn.Width = _volCompact ? volIcon : 12;
        _volIconBtn.Cursor = _volCompact ? HandCursor : Cursor.Default;
        _loopBtn.IsVisible = level < 4;
        _time.IsVisible = level < 5;
    }

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    private static double TextW(string s, Typeface tf, double size)
        => s.Length == 0 ? 0 : new NotaFormattedText(s, NotaNum.Culture, FlowDirection.LeftToRight, tf, size, null).Width;

    // "SS.cc" as the mockup prints it; a minute or more gets "M:SS.cc".
    private static string Fmt(double s)
    {
        s = Math.Max(0, s);
        int whole = (int)s, cs = (int)((s - whole) * 100);
        return whole >= 60 ? $"{whole / 60}:{whole % 60:00}.{cs:00}" : $"{whole:00}.{cs:00}";
    }

    // --- preset audition: rendered off the UI thread ---------------------------------

    // The meta line of an audition: "pad chord · 6.20 s · Nota Volt" (an effect names its
    // source on the chip instead, so it leads with the length).
    private static string[] AuditionMeta(AuditionPlan plan, double seconds)
    {
        var parts = new List<string>();
        if (!plan.IsEffect && plan.Phrase.Length > 0) parts.Add(plan.Phrase);
        if (seconds > 0) parts.Add(NotaNum.Unit(Math.Floor(seconds * 100) / 100, "0.00", "s"));
        if (plan.Device.Length > 0) parts.Add(plan.Device);
        return parts.ToArray();
    }

    private void StartRender(AuditionPlan plan, bool prefetch)
    {
        if (_preview is not { } preview) return;
        if (_job is { } running)
        {
            if (running.Plan.Key == plan.Key) { if (!prefetch) running.Prefetch = false; return; }
            running.Cancel();   // the selection moved on
        }
        var job = new RenderJob(plan, prefetch);
        _job = job;
        if (!prefetch) _renderHint.Start();
        _previewWork.RemoveAll(static task => task.IsCompleted);
        _previewWork.Add(RenderAsync(preview, job));
    }

    private async Task RenderAsync(EnginePreview preview, RenderJob job)
    {
        var plan = job.Plan;
        var (result, peaks, seconds) = await Task.Run(() =>
        {
            AuditionRig? rig = null;
            try
            {
                rig = preview.CreateAuditionRig();
                job.Attach(rig);
                if (!job.Cancelled && plan.Build(rig) &&
                    rig.Render(plan.Notes.Span, plan.Bpm, plan.PhraseBeats, plan.TailSeconds, plan.Rolling) > 0)
                {
                    var minMax = new float[PeakPoints * 2];
                    int count = rig.ReadPeaks(minMax, PeakPoints);
                    return (rig, ToAmplitudes(minMax, count), rig.Seconds);
                }
            }
            catch { /* The UI shows the existing failed-preview status. */ }
            rig?.Dispose();
            return ((AuditionRig?)null, (float[]?)null, 0d);
        });
        RenderDone(job, result, peaks, seconds);
    }

    private void RenderDone(RenderJob job, AuditionRig? rig, float[]? peaks, double seconds)
    {
        if (_job == job) { _job = null; _renderHint.Stop(); }
        if (_preview is null)
        {
            rig?.Dispose();
            return;
        }
        var plan = job.Plan;
        bool current = _plan?.Key == plan.Key;
        if (rig is null)
        {
            if (!job.Cancelled && current)
            {
                _wave.Hint = Loc.T("preview_player.no_sound_to_preview");
                _playWhenReady = null;
                StatusChanged?.Invoke(Loc.F("preview_player.preview_failed", _item?.Name));
                Refresh();
            }
            if (!current || job.Cancelled) Prefetch();
            return;
        }
        try { _preview?.StoreAudition(rig, plan.Key); }
        catch { }
        finally { rig.Dispose(); }
        var info = new FileInfoCache(seconds, AuditionMeta(plan, seconds), peaks);
        Remember(plan.Key, info);
        if (current)
        {
            _wave.Hint = null;
            ShowInfo(info);
            if (_playWhenReady == plan.Key) { _playWhenReady = null; Play(0); }
        }
        Prefetch();
    }

    // Renders the row below the selection ahead of time, so arrowing down plays at once.
    // Only when idle; a new selection cancels it (or adopts it, if it is that row).
    private void Prefetch()
    {
        if (_job is not null || _audition is null || _preview is null) return;
        if (SubjectOf(_next) is not { } s) return;
        var plan = _audition.Plan(s, _fxTrack, _samplePath, out _);
        if (plan is null || plan.Key == _plan?.Key) return;
        if (_cache.ContainsKey(plan.Key) && _preview.IsAuditionCached(plan.Key)) return;
        StartRender(plan, prefetch: true);
    }

    // --- waveform + format, decoded off the UI thread ---------------------------

    private void LoadInfo(string path)
    {
        int gen = _loadGen;
        if (_cache.TryGetValue(path, out var hit))
        {
            ShowInfo(hit);
            if (hit.Peaks is not null) return;
        }
        if (OpenDecoder is not { } open) return;
        _previewWork.RemoveAll(static task => task.IsCompleted);
        _previewWork.Add(Task.Run(() =>
        {
            try
            {
                using var job = open(path);
                if (job is null) { Post(gen, path, new FileInfoCache(0, new[] { "unsupported" }, null), final: true); return; }
                var status = job.GetStatus();
                double dur = status.SampleRate > 0 ? status.TotalFrames / status.SampleRate : 0;
                var meta = FormatMeta(path, dur, status.SampleRate, status.Channels);
                Post(gen, path, new FileInfoCache(dur, meta, null), final: false);
                var peaks = new float[PeakPoints * 2];
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (Volatile.Read(ref _loadGen) == gen)
                {
                    int r = job.Step(1 << 16);
                    if (r < 0) return;
                    bool done = r == 0;
                    // Long files fill in progressively (every ~120 ms) rather than all at the end.
                    if (done || sw.ElapsedMilliseconds > 120)
                    {
                        if (done && job.GetStatus() is { SampleRate: > 0, DecodedFrames: > 0 } end) meta = FormatMeta(path, dur = end.DecodedFrames / end.SampleRate, end.SampleRate, end.Channels);   // the readable length, not the header's (#1004)
                        Post(gen, path, new FileInfoCache(dur, meta, ToAmplitudes(peaks, job.ReadPeaks(peaks, PeakPoints))), final: done);
                        if (done) return;
                        sw.Restart();
                    }
                }
            }
            catch { /* unreadable file: leave the well empty */ }
        }));
    }

    private void Post(int gen, string path, FileInfoCache info, bool final)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_preview is null) return;
            if (final) Remember(path, info);
            if (gen == _loadGen && _plan is null && _item?.Path == path) ShowInfo(info);
        });
    }

    private void ShowInfo(FileInfoCache info)
    {
        _duration = info.Duration;
        _metaParts = info.Meta;
        _wave.SetPeaks(info.Peaks);
        Refresh();
    }

    private void Remember(string path, FileInfoCache info)
    {
        if (!_cache.ContainsKey(path))
        {
            _cacheOrder.Enqueue(path);
            while (_cacheOrder.Count > CacheMax) _cache.Remove(_cacheOrder.Dequeue());
        }
        _cache[path] = info;
    }

    // (min,max) pairs → peak magnitude per bucket; undecoded buckets (min > max) read as 0.
    private static float[] ToAmplitudes(float[] minMax, int n)
    {
        var a = new float[n];
        for (int i = 0; i < n; i++)
        {
            float mn = minMax[2 * i], mx = minMax[2 * i + 1];
            a[i] = mn > mx ? 0 : Math.Max(Math.Abs(mn), Math.Abs(mx));
        }
        return a;
    }

    // "0.34 s · 44.1k · 24-bit · M"; the bit depth only where the header says (WAV).
    private static string[] FormatMeta(string path, double dur, double sr, int channels)
    {
        var parts = new List<string>
        {
            // Truncated like the time readout, so "1.89 s" never meets "/ 01.89" rounded up to 1.90.
            dur >= 60 ? Fmt(dur) : NotaNum.Unit(Math.Floor(dur * 100) / 100, "0.00", "s"),
            NotaNum.Str(sr / 1000, "0.#") + "k",
        };
        var bits = WavBitDepth(path);
        if (bits is not null) parts.Add(bits);
        parts.Add(channels == 1 ? "M" : channels == 2 ? "S" : channels + "ch");
        return parts.ToArray();
    }

    private static string? WavBitDepth(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs);
            if (fs.Length < 12) return null;
            var riff = new string(br.ReadChars(4));
            br.ReadUInt32();
            if ((riff != "RIFF" && riff != "RF64") || new string(br.ReadChars(4)) != "WAVE") return null;
            while (fs.Position + 8 <= fs.Length)
            {
                var id = new string(br.ReadChars(4));
                uint size = br.ReadUInt32();
                if (id == "fmt " && size >= 16)
                {
                    ushort format = br.ReadUInt16();
                    br.ReadBytes(12);                     // channels, rate, byte rate, block align
                    ushort bits = br.ReadUInt16();
                    if (format == 0xFFFE && size >= 26)   // WAVE_FORMAT_EXTENSIBLE: the sub-format decides
                    {
                        br.ReadBytes(8);
                        format = br.ReadUInt16();
                    }
                    return format == 3 ? Loc.F("preview_player.bit_float", bits) : $"{bits}-bit";
                }
                fs.Position += size + (size & 1);
            }
        }
        catch { }
        return null;
    }

    // --- small builders ---------------------------------------------------------

    private static bool IsLeft(PointerPressedEventArgs e) => e.GetCurrentPoint(null).Properties.IsLeftButtonPressed;

    private static Border Chip(Control child, double w, double h, double radius) => new()
    {
        Width = w, Height = h,
        CornerRadius = new CornerRadius(radius),
        BorderThickness = new Thickness(1),
        Cursor = new Cursor(StandardCursorType.Hand),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new Panel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { child } },
    };
}

/// <summary>The player's well. WAVE: peak bars (played part in brass), a hover line with its
/// time, and the playhead. SPEC: a live spectrum of what the preview voice is playing (one
/// brass line, 30 Hz – 20 kHz, this frame only — no ballistics) over decade lines, with the
/// progress as a thin brass rule along the bottom. The WAVE / SPEC caps in the top-right
/// corner switch views; anywhere else a click asks to seek to that fraction. A hint line
/// (why there is nothing to play, "rendering…") sits centred when the well is empty.</summary>
public sealed class PreviewWaveform : Control
{
    private const double InsetX = 4, InsetY = 3;
    private const int FftN = 2048;
    private const double FLo = 30, FHi = 20000, DbFloor = -72;
    private float[]? _peaks;
    private double _duration, _pos;
    private bool _playing, _spectrum, _hasSpec;
    private double? _hover;   // 0..1
    private string? _hint;
    private Rect _toggleRect;

    private readonly float[] _scope = new float[FftN];
    private readonly double[] _re = new double[FftN], _im = new double[FftN], _hann = new double[FftN];
    private readonly double[] _db = new double[FftN / 2];
    private double _sr = 48000;

    public event Action<double>? SeekRequested;
    public event Action? ViewToggled;

    public PreviewWaveform()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = true;
        for (int i = 0; i < FftN; i++) _hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftN - 1));
    }

    public void SetPeaks(float[]? peaks) { _peaks = peaks; InvalidateVisual(); }

    /// <summary>Solid (one column per pixel) or spaced strokes for the other styles, as Appearance → Waveform sets.</summary>
    public WaveformStyle Style
    {
        get => _style;
        set { if (_style == value) return; _style = value; InvalidateVisual(); }
    }
    private WaveformStyle _style = WaveformStyle.Bars;

    public void SetState(double duration, double pos, bool playing)
    {
        _duration = duration; _pos = pos; _playing = playing;
        InvalidateVisual();
    }

    /// <summary>Centred note for an empty well (null = none).</summary>
    public string? Hint
    {
        get => _hint;
        set { _hint = value; InvalidateVisual(); }
    }

    public bool Spectrum
    {
        get => _spectrum;
        set { _spectrum = value; InvalidateVisual(); }
    }

    /// <summary>Analyses the preview voice's latest output (called on the player's poll tick).</summary>
    public void FeedSpectrum(EnginePreview preview, double sampleRate)
    {
        int n = preview.ReadScope(_scope);
        if (n < FftN) { ClearSpectrum(); return; }
        for (int i = 0; i < FftN; i++) { _re[i] = _scope[i] * _hann[i]; _im[i] = 0; }
        Fft.Transform(_re, _im);
        _sr = sampleRate > 0 ? sampleRate : 48000;
        double refMag = FftN / 4.0;
        for (int k = 1; k < FftN / 2; k++)
            _db[k] = 20 * Math.Log10(Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) / refMag + 1e-9);
        _hasSpec = true;
        InvalidateVisual();
    }

    public void ClearSpectrum() { _hasSpec = false; InvalidateVisual(); }

    private double Frac(Point p) => Math.Clamp((p.X - InsetX) / Math.Max(1, Bounds.Width - 2 * InsetX), 0, 1);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        if (_toggleRect.Contains(p)) ViewToggled?.Invoke();
        else SeekRequested?.Invoke(Frac(p));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _hover = _duration > 0 && !_toggleRect.Contains(p) ? Frac(p) : null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        var well = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, well);

        double innerW = w - 2 * InsetX, innerH = h - 2 * InsetY, mid = h / 2;
        double p = _duration > 0 ? Math.Clamp(_pos / _duration, 0, 1) : 0;
        bool started = _playing || _pos > 0;
        string? hint = _hint;

        if (_spectrum)
        {
            // Decade lines at 100 Hz, 1 kHz, 10 kHz, each labelled at the bottom.
            foreach (var (hz, label) in new[] { (100.0, "100"), (1000.0, "1k"), (10000.0, "10k") })
            {
                double x = Math.Round(InsetX + innerW * Math.Log(hz / FLo) / Math.Log(FHi / FLo)) + 0.5;
                ctx.DrawLine(NotaGraph.GridPen, new Point(x, 1), new Point(x, h - 1));
                var t = NotaGraph.AxisText(label, owner: this);
                ctx.DrawText(t, new Point(x + 2, h - t.Height - 1));
            }
            if (_hasSpec && innerW > 8)
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    double binHz = _sr / FftN;
                    int cols = Math.Max(2, (int)(innerW / 2));
                    for (int c = 0; c <= cols; c++)
                    {
                        double t0 = (double)c / cols, t1 = (double)(c + 1) / cols;
                        double f0 = FLo * Math.Pow(FHi / FLo, t0), f1 = FLo * Math.Pow(FHi / FLo, t1);
                        // The loudest bin under the column (low columns span < 1 bin: interpolate).
                        int k0 = Math.Clamp((int)(f0 / binHz), 1, FftN / 2 - 2), k1 = Math.Clamp((int)(f1 / binHz), k0, FftN / 2 - 1);
                        double db;
                        if (k1 <= k0) { double fk = f0 / binHz - k0; db = _db[k0] + (_db[k0 + 1] - _db[k0]) * Math.Clamp(fk, 0, 1); }
                        else { db = DbFloor; for (int k = k0; k <= k1; k++) db = Math.Max(db, _db[k]); }
                        double y = InsetY + innerH * Math.Clamp(db / DbFloor, 0, 1);
                        var pt = new Point(InsetX + innerW * t0, y);
                        if (c == 0) g.BeginFigure(pt, false); else g.LineTo(pt);
                    }
                    g.EndFigure(false);
                }
                ctx.DrawGeometry(null, NotaGraph.PrimaryPen, geo);
            }
            else hint ??= _peaks is null ? null : Loc.T("preview_player.play_to_see_the_spectrum");
            if (started && _duration > 0)
                ctx.FillRectangle(NotaPalette.Accent, new Rect(InsetX, h - 3, innerW * p, 1.5));
        }
        else
        {
            ctx.FillRectangle(NotaPalette.GridBeat, new Rect(1, Math.Floor(h / 2), w - 2, 1));
            if (_peaks is { Length: > 0 } peaks && innerW > 8)
            {
                // Bars: ~3.8px a bar with a 1px gap, as in the mockup (72 bars across its 274px
                // well). Solid: one gapless column per pixel, so the outline reads continuous.
                bool solid = _style == WaveformStyle.Solid;
                double gap = solid ? 0 : 1;
                int n = solid ? Math.Max(8, (int)innerW) : Math.Max(8, (int)((innerW + 1) / 3.8));
                double bw = (innerW - (n - 1) * gap) / n;
                for (int b = 0; b < n; b++)
                {
                    int s0 = b * peaks.Length / n, s1 = Math.Max(s0 + 1, (b + 1) * peaks.Length / n);
                    float m = 0;
                    for (int i = s0; i < s1 && i < peaks.Length; i++) m = Math.Max(m, peaks[i]);
                    double amp = Math.Max(0.04, Math.Pow(Math.Min(1, m), 0.55));
                    double x = (b + 0.5) / n;
                    // Played: the accent (live). Ahead of the pointer: secondary ink. At rest:
                    // neutral — a sample that is not playing carries no orange.
                    IBrush c = started && x <= p ? NotaPalette.Accent
                             : _hover is { } hv && x <= hv && x > p ? NotaPalette.TextSecondary
                             : _playing ? NotaPalette.TextMuted
                             : NotaPalette.TextFaint;
                    double bh = innerH * amp;
                    ctx.FillRectangle(c, new Rect(InsetX + b * (bw + gap), mid - bh / 2, bw, bh), solid ? 0 : 1);
                }
            }
            if (started && _duration > 0)
                ctx.FillRectangle(NotaPalette.AccentBright, new Rect(InsetX + innerW * p - 0.75, 0, 1.5, h));
        }

        if (_hover is { } f)
        {
            double hx = InsetX + innerW * f;
            ctx.FillRectangle(NotaPalette.TextTertiary, new Rect(Math.Round(hx), 0, 1, h));
            var ft = new NotaFormattedText(Fmt(f * _duration), NotaNum.Culture, FlowDirection.LeftToRight,
                                       NotaFonts.Measure, 8, NotaPalette.TextPrimary);
            double tw = ft.Width + 8, th = ft.Height + 2;
            double tx = f > 0.75 ? hx - tw - 4 : hx + 4;
            ctx.FillRectangle(NotaPalette.TrackOff, new Rect(tx, InsetY, tw, th), (float)NotaRadius.FineValue);
            ctx.DrawText(ft, new Point(tx + 4, InsetY + 1));
        }

        if (!string.IsNullOrEmpty(hint) && (_peaks is null || _spectrum))
        {
            var ht = new NotaFormattedText(hint, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Measure, 9, NotaPalette.TextTertiary)
            {
                MaxTextWidth = Math.Max(20, w - 16), MaxLineCount = 2, TextAlignment = TextAlignment.Center,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            ctx.DrawText(ht, new Point((w - ht.MaxTextWidth) / 2, (h - ht.Height) / 2));
        }

        // WAVE · SPEC, the active one in brass, top-right.
        var wave = NotaGraph.AxisText(Loc.T("preview_player.wave"), _spectrum ? NotaPalette.TextTertiary : NotaPalette.Accent, 7, this);
        var spec = NotaGraph.AxisText(Loc.T("preview_player.spec"), _spectrum ? NotaPalette.Accent : NotaPalette.TextTertiary, 7, this);
        double lw = wave.Width + 5 + spec.Width, lx = w - lw - 5, ly = 3;
        _toggleRect = new Rect(lx - 4, 0, lw + 9, ly + wave.Height + 3);
        ctx.FillRectangle(NotaPalette.BgSunken, new Rect(lx - 2, ly - 1, lw + 4, wave.Height + 2), (float)NotaRadius.FineValue);
        ctx.DrawText(wave, new Point(lx, ly));
        ctx.DrawText(spec, new Point(lx + wave.Width + 5, ly));
    }

    private static string Fmt(double s)
    {
        s = Math.Max(0, s);
        int whole = (int)s, cs = (int)((s - whole) * 100);
        return whole >= 60 ? $"{whole / 60}:{whole % 60:00}.{cs:00}" : $"{whole:00}.{cs:00}";
    }
}

/// <summary>The preview-volume fader: a thin track, a fill to the value and a small bar
/// thumb. Drag anywhere to set; ⌥-click types a level, double-click resets to 0 dB (1.0).</summary>
public sealed class PreviewVolume : Control
{
    private double _value = 0.7;
    private bool _dragging;

    /// <summary>(value, gesture finished) — persist on the second.</summary>
    public event Action<double, bool>? ValueChanged;

    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, 1); InvalidateVisual(); }
    }

    public PreviewVolume()
    {
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        ValueEntry.Attach(this, new ValueField(Loc.T("preview_player.preview_volume"), () => _value, n => NotaNum.GainDb(n),
            n => { Value = n; ValueChanged?.Invoke(_value, true); }, Default: 1));
    }

    private void SetFrom(Point p)
    {
        Value = p.X / Math.Max(1, Bounds.Width);
        ValueChanged?.Invoke(_value, false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        e.Pointer.Capture(this);
        SetFrom(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) SetFrom(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        ValueChanged?.Invoke(_value, true);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width;
        if (w <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // whole box hit-tests
        ctx.FillRectangle(NotaPalette.BorderDefault, new Rect(0, 7, w, 3), (float)NotaRadius.FineValue);
        double x = w * _value;
        ctx.FillRectangle(NotaPalette.TextSecondary, new Rect(0, 7, x, 3), (float)NotaRadius.FineValue);
        ctx.FillRectangle(NotaPalette.TextPrimary, new Rect(x - 2, 3, 4, 11), (float)NotaSkin.MapRadius(1));
    }
}
