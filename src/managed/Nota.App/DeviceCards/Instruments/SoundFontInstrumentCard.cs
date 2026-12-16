// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the SoundFont instrument's card (built-in kind 21, specs/134). One file is
// one instrument: the card shows whether it is loading, playing or can't be played (with Locate…
// for a moved file), the envelope (Attack, Decay and Release 0 … 3 s on a log scale, Sustain a
// level; each starts at the file's own value and double-click goes back to it), and Volume,
// Pan, Transpose and Fine. The card is BodyOnly: the shared shell gives
// the header (the file's name, presets, A/B, bypass, meter).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.SoundFont;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class SoundFontInstrumentCard : IInstrumentCard
{
    private static readonly int[] EnvParams =
        { SoundFontModel.Attack, SoundFontModel.Decay, SoundFontModel.Sustain, SoundFontModel.Release };

    public bool BodyOnly => true;
    public string Subtitle => Loc.T("browser.soundfont");
    public double CardWidth => 420;

    public Control Build(DeviceCardContext ctx)
    {
        var edit = ctx.EditInstrument();
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < edit.Count; i++) idx[edit.Id(i)] = i;
        (int, string) P(string id) => (idx.TryGetValue(id, out var i) ? i : -1, id);

        // The file's own envelope (telemetry 18–21): where each envelope knob resets to.
        double fileA = -1, fileD = -1, fileS = -1, fileR = -1;
        var envKnobs = new Dictionary<int, Knob>();
        var lastEnv = new float[4];
        var scope = new float[SoundFontModel.ScopeLength];
        var readouts = new List<Action>();

        var env = new VoltEnv(edit) { VerticalAlignment = VerticalAlignment.Stretch, MinHeight = 70 };
        env.Target(Loc.T("audio_clip_editor.envelope"), P("attack"), P("decay"), P("sustain"), P("release"));
        env.Shape((-1, ""), (-1, ""), (-1, ""));
        // Absolute times (0 … 3 s, log) and the sustain level: the graph draws the values as they are.
        env.Seconds = (_, n) => SoundFontModel.TimeSeconds((float)n);
        env.Format = (k, n) => Shown(EnvParams[k], (float)n, v => SoundFontModel.Format(EnvParams[k], v));

        // A time knob left where the file puts it plays the file's own time, which may lie past the
        // knob's 3 s end (the engine keeps it): its readout says so.
        string Shown(int pi, float v, Func<float, string> fmt)
        {
            double file = pi == SoundFontModel.Attack ? fileA : pi == SoundFontModel.Decay ? fileD : pi == SoundFontModel.Release ? fileR : -1;
            return file > 3.0 && Math.Abs(v - SoundFontModel.TimeValue(file)) < 1e-6f ? SoundFontModel.FormatSeconds(file) : fmt(v);
        }

        void Refresh()
        {
            env.Refresh();
            foreach (var r in readouts) r();
        }

        Control Knob(string id, string label, Func<float, string> format)
        {
            if (!idx.TryGetValue(id, out var pi)) return new Panel();
            Func<float, string> fmt = v => Shown(pi, v, format);
            var value = new TextBlock { Text = fmt(edit.Get(pi)), FontSize = 8, Foreground = TextPrimary };
            value.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
            var knob = new Knob(edit.Get(pi), 1.0) { Accent = true, Default = edit.Default(pi), Width = 32, Height = 32 };
            knob.Format = v => fmt((float)v);
            knob.ValueChanged += v => { edit.Set(pi, (float)v); value.Text = fmt((float)v); env.Refresh(); };
            knob.GestureBegin += () => edit.Begin(id);
            knob.GestureEnd += () => edit.End(id);
            ctx.AddInstFader(pi, knob, value, fmt);
            if (Array.IndexOf(EnvParams, pi) >= 0) envKnobs[pi] = knob;
            edit.BindLearn(knob, pi, label);
            readouts.Add(() => value.Text = fmt(edit.Get(pi)));
            var cell = KnobCell(label, knob, value, 64);
            cell.HorizontalAlignment = HorizontalAlignment.Center;
            return cell;
        }

        static Grid Row(params Control[] cells)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(',', cells.Select(_ => "*"))) };
            for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); g.Children.Add(cells[i]); }
            return g;
        }

        // ---- status: loading, missing (Locate…), can't play ---------------------------------
        var status = new TextBlock
        {
            FontSize = NotaType.DeviceBody, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var locate = TextButton(Loc.T("soundfont.locate"));
        locate.IsVisible = false;
        locate.HorizontalAlignment = HorizontalAlignment.Right;
        locate.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(locate).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            Locate(ctx, locate);
        };
        var statusRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, MinHeight = 22 };
        statusRow.Children.Add(status);
        Grid.SetColumn(locate, 1); statusRow.Children.Add(locate);

        // ---- preset: the file's presets, from the library's index or the file's headers -----------
        IReadOnlyList<Sf2Preset> presets = [];
        var pickerHost = new ContentControl { VerticalAlignment = VerticalAlignment.Center };
        Action syncPicker = () => { };
        int Playing()
        {
            if (scope[SoundFontModel.ScStatus] != (float)SoundFontModel.Status.Ready) return -1;
            int bank = (int)scope[SoundFontModel.ScBank], program = (int)scope[SoundFontModel.ScProgram];
            for (int i = 0; i < presets.Count; i++)
                if (presets[i].Bank == bank && presets[i].Program == program) return i;
            return -1;
        }
        void ShowPresets(IReadOnlyList<Sf2Preset> list)
        {
            presets = list;
            pickerHost.Content = SoundFontPresetPicker.Build(list, Playing, i => PickPreset(ctx, list[i]), out syncPicker);
        }
        LoadPresets(ctx, ShowPresets);
        var presetRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        presetRow.Children.Add(new TextBlock
        {
            Text = NotaText.Label(Loc.T("soundfont.preset")), FontSize = NotaType.KnobLabel, FontWeight = FontWeight.Medium,
            Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        });
        Grid.SetColumn(pickerHost, 1); presetRow.Children.Add(pickerHost);

        SoundFontModel.Status? lastStatus = null; // null until the first read (Build lists the presets)
        void Read()
        {
            Array.Clear(scope);
            if (edit.ReadScope(scope) < SoundFontModel.ScopeLength) return;
            var st = (SoundFontModel.Status)(int)scope[SoundFontModel.ScStatus];
            // The file just became playable (located, restored, put back by undo): list its presets.
            if (st == SoundFontModel.Status.Ready && lastStatus != SoundFontModel.Status.Ready && lastStatus is not null)
                LoadPresets(ctx, ShowPresets);
            lastStatus = st;
            status.Text = StatusText(st, scope, presets);
            syncPicker();
            locate.IsVisible = st == SoundFontModel.Status.Missing;
            if (st == SoundFontModel.Status.Ready && scope[SoundFontModel.ScFileRelease] > 0)
            {
                double a = scope[SoundFontModel.ScFileAttack], d = scope[SoundFontModel.ScFileDecay];
                double s = scope[SoundFontModel.ScFileSustain], r = scope[SoundFontModel.ScFileRelease];
                if (a != fileA || d != fileD || s != fileS || r != fileR)
                {
                    fileA = a; fileD = d; fileS = s; fileR = r;
                    // Double-click puts a knob back where the file has it.
                    SetDefault(SoundFontModel.Attack, SoundFontModel.TimeValue(a));
                    SetDefault(SoundFontModel.Decay, SoundFontModel.TimeValue(d));
                    SetDefault(SoundFontModel.Sustain, (float)s);
                    SetDefault(SoundFontModel.Release, SoundFontModel.TimeValue(r));
                    Refresh(); // a readout may show the file's time (past 3 s)
                }
            }
            // The engine sets the envelope controls to the file's values once it loads: redraw then.
            bool moved = false;
            for (int k = 0; k < 4; k++)
            {
                float v = EnvParams[k] < edit.Count ? edit.Get(EnvParams[k]) : 0f;
                if (v != lastEnv[k]) { lastEnv[k] = v; moved = true; }
            }
            if (moved) Refresh();
            double p = scope[SoundFontModel.ScVoiceProgress];
            // Engine stages: 0 delay · 1 attack · 2 hold · 3 decay · 4 sustain · 5 release · 6 off.
            (int at, double prog) play = (int)scope[SoundFontModel.ScVoiceStage] switch
            {
                0 => (0, 0.0), 1 => (0, p), 2 => (1, 0.0), 3 => (1, p), 4 => (2, 0.5), 5 => (3, p), _ => (4, 0.0),
            };
            if (scope[SoundFontModel.ScVoices] < 1) play = (4, 0.0);
            env.SetPlay(play.at, play.prog);
        }
        void SetDefault(int param, float v) { if (envKnobs.TryGetValue(param, out var k)) k.Default = v; }

        // ---- envelope -------------------------------------------------------------------------
        var envCells = Row(
            Knob("attack", Loc.T("common.attack"), SoundFontModel.FormatTime),
            Knob("decay", Loc.T("common.decay"), SoundFontModel.FormatTime),
            Knob("sustain", Loc.T("common.sustain"), SoundFontModel.FormatSustain),
            Knob("release", Loc.T("common.release"), SoundFontModel.FormatTime));
        var envHead = new TextBlock
        {
            Text = NotaText.Label(Loc.T("audio_clip_editor.envelope")), FontSize = NotaType.KnobLabel,
            FontWeight = FontWeight.Medium, Foreground = TextTertiary,
        };
        var envBody = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 3 };
        envBody.Children.Add(envHead);
        Grid.SetRow(env, 1); envBody.Children.Add(env);
        var cellsHost = new Border
        {
            BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 3, 0, 0), Child = envCells,
        };
        Grid.SetRow(cellsHost, 2); envBody.Children.Add(cellsHost);

        // ---- output and tuning ------------------------------------------------------------------
        var output = Row(
            Knob("volume", Loc.T("common.volume"), SoundFontModel.FormatVolume),
            Knob("pan", Loc.T("common.pan"), SoundFontModel.FormatPan),
            Knob("transpose", Loc.T("soundfont.transpose"), SoundFontModel.FormatTranspose),
            Knob("fine", Loc.T("soundfont.fine"), SoundFontModel.FormatFine));

        // After the knobs exist: the first read sets their reset values to the file's envelope.
        Read();
        ctx.AddDeviceRefresher(Read);

        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 6, Margin = new Thickness(10, 6, 10, 8) };
        body.Children.Add(presetRow);
        Grid.SetRow(statusRow, 1); body.Children.Add(statusRow);
        var envSection = Section(envBody);
        Grid.SetRow(envSection, 2); body.Children.Add(envSection);
        var outSection = Section(output);
        Grid.SetRow(outSection, 3); body.Children.Add(outSection);
        return body;
    }

    private static string StatusText(SoundFontModel.Status st, float[] scope, IReadOnlyList<Sf2Preset> presets) => st switch
    {
        SoundFontModel.Status.Loading => Loc.F("soundfont.loading", (int)(scope[SoundFontModel.ScProgress] * 100)),
        // The saved preset isn't in the file (any more): say which one plays instead.
        SoundFontModel.Status.Ready when scope[SoundFontModel.ScPresetFound] < 0.5f =>
            Loc.F("soundfont.preset_not_found", presets.FirstOrDefault(p => p.Bank == (int)scope[SoundFontModel.ScBank]
                && p.Program == (int)scope[SoundFontModel.ScProgram])?.Name ?? ""),
        SoundFontModel.Status.Ready => scope[SoundFontModel.ScVoices] > 0
            ? Loc.F("soundfont.playing", (int)scope[SoundFontModel.ScVoices]) : "",
        SoundFontModel.Status.Missing => Loc.T("soundfont.missing"),
        SoundFontModel.Status.Unplayable => (SoundFontModel.Reason)(int)scope[SoundFontModel.ScReason] switch
        {
            SoundFontModel.Reason.Unsupported => Loc.T("soundfont.unsupported"),
            _ => Loc.T("soundfont.unplayable"),
        },
        _ => Loc.T("soundfont.no_file"),
    };

    // The file's presets: from the SoundFont index when it lists the file, else read from its
    // headers off the UI thread.
    private static async void LoadPresets(DeviceCardContext ctx, Action<IReadOnlyList<Sf2Preset>> show)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } track
            || SoundFontState.Decode(track.Devices.GetPluginState(-1)) is not { Path.Length: > 0 } state) return;
        var library = App.Services?.GetService(typeof(ISoundFontLibrary)) as ISoundFontLibrary;
        if (library?.Entries.FirstOrDefault(e => string.Equals(e.Path, state.Path, StringComparison.OrdinalIgnoreCase)) is { } entry)
        {
            show(entry.Presets);
            return;
        }
        var header = await System.Threading.Tasks.Task.Run(() => Sf2Header.Read(state.Path));
        if (header.Status == Sf2Status.Playable) show(header.Presets);
    }

    // A preset from the list: the same file, that bank and program (undoable). The envelope
    // controls take the new preset's own values, as a newly inserted file does.
    private static void PickPreset(DeviceCardContext ctx, Sf2Preset preset)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } track
            || SoundFontState.Decode(track.Devices.GetPluginState(-1)) is not { } old) return;
        if (old.Bank == preset.Bank && old.Program == preset.Program) return;
        var edit = ctx.EditInstrument();
        var values = Enumerable.Range(0, SoundFontModel.ParamCount)
            .Select(i => i < edit.Count ? edit.Get(i) : SoundFontModel.Defaults[i]).ToArray();
        var state = old with { Bank = preset.Bank, Program = preset.Program, Params = values, EnvelopeFromFile = true };
        if (track.SetInstrumentStateUndoable(state.Encode())) ctx.NotifyChanged();
    }

    // Locate…: pick the moved file; the track keeps its preset and settings (undoable).
    private static async void Locate(DeviceCardContext ctx, Control anchor)
    {
        if (TopLevel.GetTopLevel(anchor) is not { } top || ctx.TargetTrack is not { IsAvailable: true } track) return;
        var library = App.Services?.GetService(typeof(ISoundFontLibrary)) as ISoundFontLibrary;
        IStorageFolder? start = null;
        if (library?.Folders.FirstOrDefault(System.IO.Directory.Exists) is { } dir)
            start = await top.StorageProvider.TryGetFolderFromPathAsync(dir);
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("soundfont.locate_title"), AllowMultiple = false, SuggestedStartLocation = start,
            FileTypeFilter = new[] { new FilePickerFileType(Loc.T("browser.soundfont")) { Patterns = new[] { "*.sf2" } } },
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path || !track.IsAvailable) return;
        var edit = ctx.EditInstrument();
        var old = SoundFontState.Decode(track.Devices.GetPluginState(-1));
        var values = Enumerable.Range(0, SoundFontModel.ParamCount)
            .Select(i => i < edit.Count ? edit.Get(i) : SoundFontModel.Defaults[i]).ToArray();
        var state = new SoundFontState(path, old?.Bank ?? -1, old?.Program ?? -1, values, old?.EnvelopeFromFile ?? true);
        if (track.SetInstrumentStateUndoable(state.Encode())) ctx.NotifyChanged();
    }
}
