// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Linq;
using Avalonia.Controls;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ModularView
{
    private static string GlobalPatchHint(GlobalRouteKind kind) => kind switch
    {
        GlobalRouteKind.Midi => Loc.T("modular.global_patch_midi_targets_hint"),
        GlobalRouteKind.Cv => Loc.T("modular.global_patch_cv_hint"),
        GlobalRouteKind.Sidechain => Loc.T("modular.global_patch_key_hint"),
        GlobalRouteKind.Send => Loc.T("modular.global_patch_send_hint"),
        _ => Loc.T("modular.global_patch_audio_targets_hint"),
    };

    private bool CurrentGlobalMidi(GlobalNode node, bool output)
        => CurrentGlobalTrack(node) && ModularGlobalGraph.Build(_tracks, _midi).Nodes.Any(n => n.Key == node.Key
            && n.ObjectId == node.ObjectId && n.Ports.Any(p => p.Output == output
                && p.Signal == PortKind.Midi && p.Purpose == GlobalRouteKind.Midi));

    internal bool ConnectGlobalMidi(GNode from, GNode to, GlobalPort input)
    {
        if (from.Global is not { Missing: false } source || to.Global is not { Missing: false } target
            || source.Address.Track == target.Address.Track
            || input is not { Output: false, Signal: PortKind.Midi, Purpose: GlobalRouteKind.Midi, Key: "midi_in" }
            || !target.Ports.Contains(input))
        { _status.Text = Loc.T("modular.global_midi_requires_input"); return false; }
        if (!CurrentGlobalMidi(source, true) || !CurrentGlobalMidi(target, false) || TrackOf(target.Address.Track) is not { } targetTrack)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        var sources = targetTrack.GetMidiSources();
        if (sources.Contains(source.Address.Track)) return true;
        return ApplyGlobalMidiSources(target.Address.Track, sources.Append(source.Address.Track).ToArray());
    }

    private bool ApplyGlobalMidiSources(int receiver, int[] sources)
    {
        if (TrackOf(receiver)?.SetMidiSources(sources) != true)
        { _status.Text = Loc.T("modular.global_midi_rejected"); return false; }
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    private bool CurrentGlobalMidiRoute(GlobalEdge route)
        => route.Kind == GlobalRouteKind.Midi && CurrentGlobalMidi(route.To, false)
            && (route.From.Missing || CurrentGlobalMidi(route.From, true))
            && TrackOf(route.To.Address.Track) is { } toTrack
            && toTrack.GetMidiSources().Contains(route.From.Address.Track);

    internal bool DisconnectGlobalMidi(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Midi } route) return false;
        if (!CurrentGlobalMidiRoute(route) || TrackOf(route.To.Address.Track) is not { } toTrack)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        return ApplyGlobalMidiSources(route.To.Address.Track,
            toTrack.GetMidiSources().Where(id => id != route.From.Address.Track).ToArray());
    }

    private void ShowGlobalMidiEditor(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Midi } route || TrackOf(route.To.Address.Track) is not { } toTrack) return;
        _globalRouteInspector?.Hide();
        var flyout = _globalRouteInspector = new Flyout();
        var sources = toTrack.GetMidiSources();
        var choices = ModularGlobalGraph.Build(_tracks, _midi).Nodes.Where(n => !n.Missing
            && n.Address.Track != route.To.Address.Track
            && (!sources.Contains(n.Address.Track) || n.Address.Track == route.From.Address.Track)
            && n.Ports.Any(p => p.Output && p.Signal == PortKind.Midi && p.Purpose == GlobalRouteKind.Midi)).ToArray();
        int selected = System.Array.FindIndex(choices, n => n.Address.Track == route.From.Address.Track);
        var source = new ComboBox { ItemsSource = choices.Select(n => n.Owner).ToArray(), SelectedIndex = selected };
        source.SelectionChanged += (_, _) =>
        {
            if (!ReferenceEquals(_globalRouteInspector, flyout) || source.SelectedIndex < 0) return;
            var replacement = choices[source.SelectedIndex];
            if (replacement.Address.Track == route.From.Address.Track) return;
            if (!CurrentGlobalMidiRoute(route) || !CurrentGlobalMidi(replacement, true)
                || TrackOf(route.To.Address.Track)?.GetMidiSources().SequenceEqual(sources) != true)
            { _status.Text = Loc.T("modular.global_endpoint_changed"); source.SelectedIndex = selected; return; }
            var updated = sources.Select(id => id == route.From.Address.Track ? replacement.Address.Track : id).ToArray();
            if (ApplyGlobalMidiSources(route.To.Address.Track, updated)) flyout.Hide();
            else source.SelectedIndex = selected;
        };
        var disconnect = new Button { Content = Loc.T("modular.global_disconnect_midi") };
        disconnect.Click += (_, _) =>
        {
            if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
            flyout.Hide(); DisconnectGlobalMidi(edge);
        };
        var content = new StackPanel { Width = 300, Spacing = 8 };
        content.Children.Add(new TextBlock { Text = Loc.T("modular.global_midi_route"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = route.From.Owner + " → " + route.To.Owner, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = Loc.T("modular.global_midi_source") });
        content.Children.Add(source); content.Children.Add(disconnect); flyout.Content = content;
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalRouteInspector, flyout)) _globalRouteInspector = null; };
        flyout.ShowAt(_viewport);
    }
}
