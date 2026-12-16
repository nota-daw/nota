// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using static Nota.App.DspVisuals;

namespace Nota.App;

internal sealed class DspMonitor : NotaWindow
{
    private readonly EngineDiagnostics _diagnostics;
    private readonly AudioIo _audio;
    private readonly IProcessCpu _process;
    private readonly DspHistory _history = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly ISystemUsageReader _reader;
    private Task<SystemUsage>? _reading;
    private SystemUsage _usage = new(null, []);
    private double _last;
    private double[] _previous = [];
    private readonly TextBlock _load = Label("", 34, true), _budget = Label(), _ram = Label();
    private readonly TextBlock _mean = Label("", 13, true), _peak = Label("", 13, true), _dropouts = Label("", 13, true);
    private readonly TextBlock _private = Label(), _other = Label(), _available = Label();
    private readonly TextBlock _rate = Label("", 15, true), _buffer = Label("", 15, true), _cpu = Label("", 15, true);
    private readonly UsageBar _memory = new();
    private readonly DspGraph _graph;
    private readonly DspAdvanced _advanced = new() { IsVisible = false };
    private readonly TextBlock _start = Label();
    private int _seconds = 30;
    private static string Missing => Loc.T("monitor.unavailable");
    internal static string Percent(double? value) => value is double v ? NotaNum.Unit(v, "0", "%") : "—";

    internal DspMonitor(EngineDiagnostics diagnostics, AudioIo audio, IProcessCpu process, ISystemUsageReader reader, Action settings)
    {
        _diagnostics = diagnostics;
        _audio = audio;
        _process = process;
        _reader = reader;
        Title = Loc.T("monitor.title");
        Width = 486;
        Height = 685;
        MinWidth = 456;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var readout = Label();
        _graph = new DspGraph(readout);
        int[] intervals = [10, 30, 60];
        var range = new ComboBox
        {
            ItemsSource = intervals.Select(v => NotaNum.Unit(v, "0", "s")).ToArray(),
            SelectedIndex = 1, MinWidth = 86, Focusable = true, IsTabStop = true,
        };
        Avalonia.Automation.AutomationProperties.SetName(range, Loc.T("monitor.interval"));
        range.SelectionChanged += (_, _) =>
        {
            if (range.SelectedIndex < 0) return;
            _seconds = intervals[range.SelectedIndex];
            DrawHistory();
        };
        var reset = ActionButton(Loc.T("monitor.reset"), () =>
        {
            _history.Reset(_diagnostics.XrunCount);
            DrawHistory();
        });
        var device = ActionButton(Loc.T("monitor.settings"), settings);
        var axes = new Grid { RowDefinitions = new("Auto,*,Auto") };
        for (int i = 0; i < 3; ++i)
        {
            var mark = Label(Percent(100 - 50 * i), 11);
            Grid.SetRow(mark, i);
            axes.Children.Add(mark);
        }
        var overview = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Card(Row("*,Auto", Label(Loc.T("monitor.load"), 14, true), range),
                    Row("Auto,*", _load, _budget), Row("*,Auto", _graph, axes),
                    Row("Auto,*,Auto", _start, readout, Label(Loc.T("monitor.now"))),
                    Row("Auto,*,Auto,*,Auto,Auto", Label(Loc.T("monitor.average")), _mean,
                        Label(Loc.T("monitor.peak")), _peak, Label(Loc.T("monitor.dropouts")), _dropouts)),
                Card(Row("*,Auto", Label(Loc.T("monitor.ram"), 14, true), _ram),
                    _memory, Row("*,*,Auto", _private, _other, _available)),
                Card(Row("*,*,*", Field(Loc.T("monitor.rate"), _rate), Field(Loc.T("monitor.buffer"), _buffer),
                    Field(Loc.T("monitor.process"), _cpu)), device),
                reset,
            },
        };
        reset.HorizontalAlignment = HorizontalAlignment.Right;
        ToolTip.SetTip(_private, Loc.T("monitor.private_hint"));
        ToolTip.SetTip(_cpu, ProcessCpuScale.Unit(ProcessCpuScale.WholeMachine));
        var state = Label(Loc.T("monitor.live"), 13, true);
        var pause = ActionButton(Loc.T("monitor.pause"));
        pause.Click += (_, _) =>
        {
            _history.TogglePause();
            state.Text = _history.Paused ? Loc.T("monitor.paused") : Loc.T("monitor.live");
            pause.Content = _history.Paused ? Loc.T("monitor.resume") : Loc.T("monitor.pause");
            if (!_history.Paused) Refresh();
        };
        var expand = Icon(Loc.T("monitor.expand"), GlyphKind.Expand, () =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        var scroll = new ScrollViewer { Content = new StackPanel { Children = { overview, _advanced } } };
        var summary = ActionButton(Loc.T("monitor.overview"));
        var advanced = ActionButton(Loc.T("monitor.advanced"));
        void Select(bool detail)
        {
            overview.IsVisible = !detail;
            _advanced.IsVisible = detail;
            summary.Background = detail ? NotaPalette.SurfaceInset : NotaPalette.SurfaceActive;
            advanced.Background = detail ? NotaPalette.SurfaceActive : NotaPalette.SurfaceInset;
            scroll.Offset = default;
        }
        summary.Click += (_, _) => Select(false);
        advanced.Click += (_, _) => Select(true);
        Select(false);
        var tabs = Row("*,*", summary, advanced);
        var header = Row("Auto,*,Auto,Auto", new Glyph(GlyphKind.Levels, 17), state, pause, expand);
        var body = new Grid { RowDefinitions = new("Auto,Auto,*"), RowSpacing = 10, Margin = new Thickness(14) };
        Grid.SetRow(tabs, 1);
        Grid.SetRow(scroll, 2);
        body.Children.Add(header);
        body.Children.Add(tabs);
        body.Children.Add(scroll);
        SetBody(body);
        _timer.Tick += (_, _) => Sample();
        Opened += (_, _) => { Sample(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private static StackPanel Field(string name, TextBlock value) =>
        new() { Spacing = 5, Children = { Label(name), value } };

    private double?[] _rates = [];
    private double? _current, _processPercent;
    private double _hz;
    private int _frames;

    private void Sample()
    {
        double now = _clock.Elapsed.TotalSeconds;
        bool running = _audio.IsRunning;
        _current = running ? _diagnostics.CpuLoad * 100 : null;
        _history.Add(now, _current, _diagnostics.XrunCount);
        _hz = running ? _audio.NegotiatedSampleRate : 0;
        _frames = running ? _audio.NegotiatedBufferFrames : 0;
        if (_reading == null || now - _last >= 0.9)
        {
            if (_reading is { IsCompletedSuccessfully: true }) _usage = _reading.Result;
            if (_reading is not { IsCompleted: false }) _reading = Task.Run(_reader.Read);
            double[] times = _diagnostics.ReadAudioThreadCpuSeconds();
            _rates = DspHistory.ThreadRates(now - _last, _previous, times);
            _previous = times;
            _last = now;
            _processPercent = _process.CorePercent() is double cpu
                ? ProcessCpuScale.ToDisplay(cpu, _process.LogicalCpus, ProcessCpuScale.WholeMachine) : null;
        }
        if (!_history.Paused) Refresh();
    }

    private void DrawHistory()
    {
        var points = _history.Visible(_seconds);
        _graph.Update(points, _seconds);
        _start.Text = NotaNum.Unit(-_seconds, "0", "s");
        _mean.Text = Percent(points.Average(p => p.Load));
        _peak.Text = Percent(points.Max(p => p.Load));
        int dropouts = points.Sum(p => p.Dropouts);
        _dropouts.Text = dropouts.ToString(NotaNum.Culture);
        _dropouts.Foreground = dropouts > 0 ? NotaPalette.Danger : NotaPalette.TextHeading;
    }

    private void Refresh()
    {
        DrawHistory();
        _load.Text = Percent(_current);
        _budget.Text = _hz > 0 && _frames > 0 && _current is double load
            ? Loc.F("monitor.budget", (10 * _frames * load / _hz).ToString("0.00"), (1000 * _frames / _hz).ToString("0.00"))
            : Missing;
        _rate.Text = _hz > 0 ? NotaNum.Unit(_hz / 1000, "0.###", "kHz") : "—";
        _buffer.Text = _frames > 0 ? Loc.F("monitor.frames", _frames) : "—";
        _cpu.Text = Percent(_processPercent);
        _advanced.Update(_usage.Cpus, _rates);
        var ram = _usage.Ram;
        static string Size(long? bytes) => bytes.HasValue ? NotaNum.Unit(bytes.Value / 1073741824d, "0.#", "GiB") : "—";
        _ram.Text = ram is { } r ? Loc.F("monitor.total", Size(r.Used), Size(r.Total), Percent(100d * r.Used / r.Total)) : Missing;
        _private.Text = Loc.F("monitor.private", Size(ram?.Private));
        _other.Text = Loc.F("monitor.other", Size(ram?.Other));
        _available.Text = Loc.F("monitor.available", Size(ram?.Available));
        _memory.Show(100d * ram?.Private / ram?.Total, NotaPalette.Teal, 100d * ram?.Used / ram?.Total ?? 0);
    }
}
