// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nota.Application.Localization;
using Nota.Application;
using static Nota.App.DspVisuals;

namespace Nota.App;

internal sealed class DspAdvanced : StackPanel
{
    private readonly StackPanel _system = new() { Spacing = 9 };
    private readonly StackPanel _audio = new() { Spacing = 9 };
    private readonly TextBlock _count = Label();
    private readonly TextBlock _busiest = Label();
    private readonly List<(UsageBar Bar, TextBlock Value)> _workers = [];
    private readonly Dictionary<int, (UsageBar Bar, TextBlock Value)> _processors = new();
    private (int, int?)[] _topology = [];

    internal DspAdvanced()
    {
        Spacing = 10;
        Children.Add(Card(Row("*,Auto", Label(Loc.T("monitor.system"), 14, true), _count),
            new ScrollViewer { Content = _system, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }, _busiest));
        Children.Add(Card(Row("*,Auto", Label(Loc.T("monitor.audio_threads"), 14, true),
            Label(Loc.T("monitor.one_cpu"))), _audio));
        _system.Children.Add(Label(Loc.T("monitor.unavailable")));
    }

    private void ArrangeCores(LogicalUsage[] cpus)
    {
        _topology = cpus.Select(c => (c.Id, c.Core)).ToArray();
        _system.Children.Clear();
        _processors.Clear();
        var groups = cpus.GroupBy(c => c.Core ?? ~c.Id).ToArray();
        bool known = cpus.All(c => c.Core.HasValue);
        _count.Text = known ? Loc.F("monitor.count", groups.Length, cpus.Length) : Loc.T("monitor.unknown_cores");
        if (groups.Length == 0)
        {
            _system.Children.Add(Label(Loc.T("monitor.unavailable")));
            return;
        }
        int width = groups.Max(g => g.Count());
        string columns = "68" + string.Concat(Enumerable.Repeat(",*", width));
        var headings = new List<Control> { Label(known ? Loc.T("monitor.core") : Loc.T("monitor.cpu")) };
        for (int i = 1; i <= width; i++) headings.Add(Label(Loc.F("monitor.thread", i)));
        _system.Children.Add(Row(columns, headings.ToArray()));
        for (int i = 0; i < groups.Length; i++)
        {
            var cells = new List<Control> { Label((i + 1).ToString(), 13, true) };
            foreach (var cpu in groups[i])
            {
                var meter = new UsageBar { MinWidth = 62 };
                var value = Label();
                _processors[cpu.Id] = (meter, value);
                var cell = Row("*,44", meter, value);
                ToolTip.SetTip(cell, Loc.F("monitor.logical", cpu.Id));
                cells.Add(cell);
            }
            _system.Children.Add(Row(columns, cells.ToArray()));
        }
    }

    internal void Update(LogicalUsage[] cpus, double?[] threads)
    {
        if (!_topology.SequenceEqual(cpus.Select(c => (c.Id, c.Core)))) ArrangeCores(cpus);
        var busiest = cpus.Where(c => c.Percent.HasValue).OrderByDescending(c => c.Percent).FirstOrDefault();
        _busiest.Text = busiest.Percent.HasValue
            ? Loc.F("monitor.busiest", busiest.Id, DspMonitor.Percent(busiest.Percent)) : Loc.T("monitor.unavailable");
        foreach (var cpu in cpus)
        {
            var (bar, value) = _processors[cpu.Id];
            bool hot = busiest.Percent.HasValue && cpu.Id == busiest.Id;
            value.Text = DspMonitor.Percent(cpu.Percent);
            value.Foreground = hot ? NotaPalette.Danger : NotaPalette.TextPrimary;
            bar.Show(cpu.Percent, hot ? NotaPalette.Danger : cpu.Percent >= 75 ? NotaPalette.Warning : NotaPalette.Steel);
        }
        if (_workers.Count != threads.Length)
        {
            _audio.Children.Clear();
            _workers.Clear();
            for (int i = 0; i < threads.Length; ++i)
            {
                var bar = new UsageBar();
                var value = Label();
                _workers.Add((bar, value));
                string name = i == 0 ? Loc.T("monitor.callback") : Loc.F("monitor.worker", i);
                _audio.Children.Add(Row("128,*,44", Label(name, 12, i == 0), bar, value));
            }
        }
        for (int i = 0; i < threads.Length; ++i)
        {
            _workers[i].Bar.Show(threads[i], NotaPalette.Teal);
            _workers[i].Value.Text = DspMonitor.Percent(threads[i]);
        }
    }
}
