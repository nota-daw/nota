// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// "Ports and channels…" for an instrument track's MIDI input (specs/115 US2): each MIDI port the
// track could listen to, with sixteen channel toggles — any set, not necessarily contiguous —
// so two controllers can play one instrument while the rest stay free for other tracks. A port
// the track lists that isn't connected keeps its row under its saved name, marked missing, and
// keeps its channels (FR-006). Edits apply live, like the other input pickers.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Application.Midi;

namespace Nota.App;

public sealed class MidiInputPortsWindow : NotaWindow
{
    private readonly MidiIo _midi;
    private readonly Nota.Engine.Track _track;
    private readonly Action? _edited;
    private readonly StackPanel _rows = new() { Spacing = 6 };

    public MidiInputPortsWindow(MidiIo midi, Nota.Engine.Track track, Action? edited = null)
    {
        _midi = midi;
        _track = track;
        _edited = edited;
        Title = Loc.F("midi_input.ports.title", track.Name);
        Width = 620;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.BgApp;

        var all = new Button { Content = Loc.T("midi_input.all_inputs"), Classes = { "ghost" } };
        all.Click += (_, _) => { Apply(allInputs: true, []); Rebuild(); };
        var close = new Button { Content = Loc.T("common.close"), Classes = { "primary" } };
        close.Click += (_, _) => Close();

        SetBody(new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = Loc.T("midi_input.ports.caption"), Classes = { "Caption" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = 420, Content = _rows },
                new DockPanel
                {
                    Children =
                    {
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { all } },
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { close } },
                    },
                },
            },
        });
        Rebuild();
    }

    // Every enabled connected input, then a listed port that isn't connected (by its saved name).
    private List<(string Uid, string Name, RouteAvailability State)> Ports(IReadOnlyList<TrackMidiRoute> routes)
    {
        var ports = _midi.GetPorts();
        var rows = new List<(string, string, RouteAvailability)>();
        IReadOnlyList<ConnectedDevice> devices;
        try { devices = MidiIo.GetInputDevices(); }
        catch (InvalidOperationException) { devices = []; }
        foreach (var d in devices)
            if (_midi.IsInputEnabled(d.Uid) || routes.Any(r => r.Uid == d.Uid))
                rows.Add((d.Uid, d.Name.Length > 0 ? d.Name : d.Uid, MidiRouteResolver.ResolveInput(ports, d.Uid)));
        foreach (var p in ports.Where(p => p.Uid.StartsWith("test:", StringComparison.Ordinal) && rows.All(r => r.Item1 != p.Uid)))
            rows.Add((p.Uid, p.Name, RouteAvailability.Available));
        foreach (var r in routes.Where(r => rows.All(x => x.Item1 != r.Uid)))
            rows.Add((r.Uid, r.Name.Length > 0 ? r.Name : r.Uid, RouteAvailability.Missing));
        return rows;
    }

    private void Rebuild()
    {
        _rows.Children.Clear();
        if (!_track.IsAvailable) return;
        var (allInputs, _, routes) = _track.GetMidiInputs();
        var ports = Ports(routes);
        if (ports.Count == 0)
        {
            _rows.Children.Add(new TextBlock { Text = Loc.T("midi_input.ports.none"), Foreground = NotaPalette.TextTertiary, FontSize = 10 });
            return;
        }
        if (!allInputs && routes.Count == 0)
            _rows.Children.Add(new TextBlock { Text = Loc.T("midi_input.ports.no_input"), Foreground = NotaPalette.TextSecondary, FontSize = 11, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        foreach (var (uid, name, state) in ports) _rows.Children.Add(Row(allInputs, routes, uid, name, state));
    }

    private Control Row(bool allInputs, IReadOnlyList<TrackMidiRoute> routes, string uid, string name, RouteAvailability state)
    {
        ushort mask = allInputs ? (ushort)0 : routes.FirstOrDefault(r => r.Uid == uid).Channels;
        string label = state switch
        {
            RouteAvailability.Missing => Loc.F("midi_input.not_connected", name),
            RouteAvailability.OverLimit => Loc.F("midi_input.ports.over_limit", name),
            RouteAvailability.Ambiguous => Loc.F("midi_input.ports.ambiguous", name),
            _ => name,
        };
        var title = new TextBlock
        {
            Text = label, FontSize = 11, Width = 150, VerticalAlignment = VerticalAlignment.Center,
            Foreground = state == RouteAvailability.Available ? NotaPalette.TextPrimary : NotaPalette.TextTertiary,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        var cells = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (int c = 1; c <= 16; c++)
        {
            int ch = c;
            var t = new ToggleButton
            {
                Content = ch.ToString(System.Globalization.CultureInfo.CurrentCulture), Classes = { "seg" },
                IsChecked = ((mask >> (ch - 1)) & 1) != 0, MinWidth = 24, Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            ToolTip.SetTip(t, Loc.F("midi_input.channel_n", ch));
            t.IsCheckedChanged += (_, _) => Toggle(uid, name, ch, t.IsChecked == true);
            cells.Children.Add(t);
        }
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { title, cells } };
    }

    // One channel of one port on or off. Turning the last one off leaves no input at all, never
    // every input: All inputs is its own button.
    private void Toggle(string uid, string name, int channel, bool on)
    {
        if (!_track.IsAvailable) return;
        var (allInputs, _, currentRoutes) = _track.GetMidiInputs();
        var routes = allInputs ? new List<TrackMidiRoute>() : currentRoutes.ToList();
        int at = routes.FindIndex(r => r.Uid == uid);
        ushort bit = (ushort)(1 << (channel - 1));
        ushort m = (ushort)((at >= 0 ? routes[at].Channels : 0) & ~bit);
        if (on) m |= bit;
        if (at >= 0)
        {
            if (m == 0) routes.RemoveAt(at);
            else routes[at] = routes[at] with { Channels = m };
        }
        else if (m != 0) routes.Add(new TrackMidiRoute(uid, m, name));
        Apply(allInputs: false, routes);
        if (routes.Count == 0 || at < 0) Rebuild(); // the no-input line comes and goes
    }

    private void Apply(bool allInputs, IReadOnlyList<TrackMidiRoute> routes)
    {
        if (_track.IsAvailable && _track.SetMidiInputs(allInputs, ushort.MaxValue, routes))
            _edited?.Invoke();
    }
}
