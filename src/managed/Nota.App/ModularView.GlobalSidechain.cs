// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using SidechainKey = Nota.Engine.SidechainKey;

namespace Nota.App;

public sealed partial class ModularView
{
    private static bool CompatibleGlobalSidechain(GlobalPort? output, GlobalPort input)
        => input is { Output: false, Purpose: GlobalRouteKind.Sidechain, Key: "key" }
            && output is { Output: true } && output.Signal == input.Signal
            && (output.Signal == PortKind.Midi && output.Purpose == GlobalRouteKind.Midi
                || output.Signal == PortKind.Audio && output.Purpose is GlobalRouteKind.Main or GlobalRouteKind.Sidechain);

    private bool CurrentGlobalPort(GlobalNode node, GlobalPort port)
        => CurrentGlobalTrack(node) && GlobalProjection().Nodes.Any(n => n.Key == node.Key
            && n.Address == node.Address && n.ObjectId == node.ObjectId && n.Ports.Any(p => p.Key == port.Key && p.Output == port.Output
                && p.Signal == port.Signal && p.Purpose == port.Purpose && p.Parameter == port.Parameter));

    private bool ReadGlobalSidechain(GlobalNode node, out Nota.Engine.SidechainSettings settings)
    {
        var a = node.Address;
        if (TrackOf(a.Track) is { } track)
            return track.TryGetRoutingSidechain(a.Rack, a.Chain, a.Kind == GlobalNodeKind.Instrument ? 0 : 1,
                a.Kind == GlobalNodeKind.Instrument ? -1 : a.Slot, out settings);
        settings = default;
        return false;
    }

    private bool ApplyGlobalSidechain(GlobalNode target, Nota.Engine.SidechainSettings settings)
    {
        var a = target.Address;
        int result = TrackOf(a.Track)?.SetRoutingSidechain(a.Rack, a.Chain,
            a.Kind == GlobalNodeKind.Instrument ? 0 : 1, a.Kind == GlobalNodeKind.Instrument ? -1 : a.Slot, settings) ?? -1;
        if (result != 0)
        { _status.Text = result == -2 ? Loc.T("modular.global_key_pool_full") : Loc.T("modular.global_endpoint_changed"); return false; }
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    internal bool ConnectGlobalSidechain(GNode from, GlobalPort output, GNode to, GlobalPort input)
    {
        if (from.Global is not { Missing: false } source || to.Global is not { Missing: false } target
            || !CompatibleGlobalSidechain(output, input))
        { _status.Text = Loc.T("modular.global_incompatible_key"); return false; }
        if (!CurrentGlobalPort(source, output) || !CurrentGlobalPort(target, input) || !ReadGlobalSidechain(target, out var current))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        int part = -1; bool pre = false;
        if (output.Purpose == GlobalRouteKind.Sidechain)
        {
            var fields = output.Key.Split(':');
            if (fields.Length != 3 || fields[0] != "key" || !int.TryParse(fields[1], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out part) || !bool.TryParse(fields[2], out pre)) return false;
        }
        else if (output.Signal == PortKind.Audio && source.Address.Kind != GlobalNodeKind.Output) return false;
        var next = current with { Source = source.Address.Track, Part = part,
            TapPre = output.Signal == PortKind.Midi ? current.TapPre : target.Address.Kind != GlobalNodeKind.Instrument && pre };
        return next == current || ApplyGlobalSidechain(target, next);
    }

    private bool CurrentGlobalSidechainRoute(GlobalEdge route, out Nota.Engine.SidechainSettings settings)
    {
        settings = default;
        var input = route.To.Ports.SingleOrDefault(p => p.Key == route.ToPort && !p.Output);
        var output = route.From.Ports.SingleOrDefault(p => p.Key == route.FromPort && p.Output);
        return input is not null && CurrentGlobalPort(route.To, input)
            && (route.From.Missing || output is not null && CurrentGlobalPort(route.From, output))
            && ReadGlobalSidechain(route.To, out settings) && settings.Source == route.From.Address.Track
            && settings.Part == route.SourcePart && settings.TapPre == route.TapPre;
    }

    internal bool DisconnectGlobalSidechain(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Sidechain } route) return false;
        if (!CurrentGlobalSidechainRoute(route, out var current))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        return ApplyGlobalSidechain(route.To, current with { Source = -1, Part = -1 });
    }

    private void ShowGlobalSidechainEditor(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Sidechain } route || !CurrentGlobalSidechainRoute(route, out var expected)) return;
        _globalRouteInspector?.Hide();
        var flyout = _globalRouteInspector = new Flyout();
        bool midi = route.To.Ports.Single(p => p.Key == route.ToPort && !p.Output).Signal == PortKind.Midi;
        bool shaping = !midi && route.To.Address.Kind != GlobalNodeKind.Instrument;
        var choices = ModularGlobalGraph.Build(_tracks, _midi).Nodes.Where(n => !n.Missing
            && n.Address.Track != _tracks.Master.Id && (midi
                ? n.Ports.Any(p => p.Output && p.Signal == PortKind.Midi && p.Purpose == GlobalRouteKind.Midi)
                : n.Address.Kind == GlobalNodeKind.Output)).ToList();
        if (!choices.Any(n => n.Address.Track == expected.Source)) choices.Insert(0, route.From);
        var source = new ComboBox { ItemsSource = choices.Select(n => n.Owner.Length > 0 ? n.Owner : n.Title).ToArray(),
            SelectedIndex = choices.FindIndex(n => n.Address.Track == expected.Source) };
        var parts = new ComboBox(); var partIds = new List<int>();
        void FillParts(bool keep)
        {
            var labels = new List<string> { Loc.T("modular.global_whole_track") }; partIds.Clear(); partIds.Add(-1);
            int id = source.SelectedIndex >= 0 ? choices[source.SelectedIndex].Address.Track : -1;
            if (!midi && TrackOf(id)?.Devices is { } dev)
                for (int i = 0; i < dev.PartCount; ++i)
                { labels.Add(dev.GetPartName(i)); partIds.Add(i); }
            if (keep && expected.Part == SidechainKey.Missing)
            { labels.Add(Loc.T("modular.global_missing_source")); partIds.Add(SidechainKey.Missing); }
            parts.ItemsSource = labels; parts.SelectedIndex = keep ? Math.Max(0, partIds.IndexOf(expected.Part)) : 0;
        }
        FillParts(true); source.SelectionChanged += (_, _) => FillParts(false);
        var tap = new ComboBox { ItemsSource = new[] { Loc.T("modular.global_post_fader"), Loc.T("modular.global_pre_effects") },
            SelectedIndex = expected.TapPre ? 1 : 0 };
        decimal initialGain = (decimal)Math.Clamp(expected.GainDb, -120f, 120f);
        var gain = new NumericUpDown { Classes = { "field" }, Minimum = -120, Maximum = 120, Increment = 1, Value = initialGain, FormatString = "0.0" };
        var apply = new Button { Content = Loc.T("modular.global_apply_route") };
        apply.Click += (_, _) =>
        {
            if (!ReferenceEquals(_globalRouteInspector, flyout) || source.SelectedIndex < 0 || parts.SelectedIndex < 0) return;
            var selected = choices[source.SelectedIndex];
            if (!CurrentGlobalSidechainRoute(route, out var current) || current != expected
                || !selected.Missing && !CurrentGlobalTrack(selected))
            { _status.Text = Loc.T("modular.global_endpoint_changed"); return; }
            var next = current with { Source = selected.Address.Track, Part = partIds[parts.SelectedIndex],
                TapPre = shaping ? tap.SelectedIndex == 1 : current.TapPre,
                GainDb = shaping && gain.Value is { } value && value != initialGain ? (float)value : current.GainDb };
            if (next == current) { flyout.Hide(); return; }
            if (ApplyGlobalSidechain(route.To, next)) flyout.Hide();
        };
        var disconnect = new Button { Content = Loc.T("modular.global_disconnect_key") };
        disconnect.Click += (_, _) =>
        {
            if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
            flyout.Hide(); DisconnectGlobalSidechain(edge);
        };
        var content = new StackPanel { Width = 320, Spacing = 8 };
        content.Children.Add(new TextBlock { Text = Loc.T("modular.global_key_route"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = route.From.Owner + " → " + route.To.Owner + " / " + route.To.Title,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = Loc.T("modular.global_route_source") }); content.Children.Add(source);
        if (!midi) { content.Children.Add(new TextBlock { Text = Loc.T("modular.global_route_part") }); content.Children.Add(parts); }
        if (shaping)
        {
            content.Children.Add(tap); content.Children.Add(new TextBlock { Text = Loc.T("modular.global_detector_gain") }); content.Children.Add(gain);
        }
        content.Children.Add(apply); content.Children.Add(disconnect); flyout.Content = content;
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalRouteInspector, flyout)) _globalRouteInspector = null; };
        flyout.ShowAt(_viewport);
    }
}
