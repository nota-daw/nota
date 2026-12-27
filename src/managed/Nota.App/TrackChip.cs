// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Device panel · the header's track chip (1d/1e): colour dot, name, and a live summary of the track's
// routing and latency; "off" and a button to bring it back while the track is off (specs/153).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal static class TrackChip
{
    /// <summary>The chip for the track's present state, or null when <paramref name="key"/> says it is already shown.</summary>
    public static Control? Render(TrackCollection tracks, AudioIo audio, int trackId, ref string key, Action activate)
    {
        string name = Name(tracks, trackId), summary = Summary(tracks, audio, trackId);
        var off = tracks.FindById(trackId) is { IsOff: true } track ? track : null;
        if (off is not null) summary = TrackPower.OffWithGroup(off) ? Loc.T("track_power.off_with_group") : Loc.T("track_power.off");
        string now = string.Join('\n', off is null ? "on" : "off", name, summary, (OrMaster(tracks, trackId)?.ColorIndex ?? -1).ToString(NotaNum.Culture));
        if (now == key) return null;
        key = now;

        var colour = ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(tracks, trackId));
        var chip = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Rectangle { Width = 8, Height = 8, RadiusX = 2, RadiusY = 2, Fill = TrackPower.Stripe(colour, off is not null), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = name, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = summary, Classes = { "Caption" }, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        if (off is null) return chip;
        var button = new Button { Content = Loc.T("track_power.activate_short"), Height = 22, Padding = new Thickness(9, 0), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => activate();
        chip.Children.Add(button);
        return chip;
    }

    private static Track? OrMaster(TrackCollection tracks, int id) => id == tracks.Master.Id ? tracks.Master : tracks.FindById(id);

    public static bool Info(TrackCollection tracks, int trackId, out TrackSnapshot info)
    {
        if (tracks.FindById(trackId) is { } track && track.TryGetSnapshot(out info)) return true;
        info = default;
        return false;
    }

    public static string Name(TrackCollection tracks, int trackId)
    {
        if (trackId == tracks.Master.Id) return tracks.Master.Name is { Length: > 0 } m ? m : Loc.T("common.master");
        string stored = tracks.FindById(trackId)?.Name ?? "";
        if (stored.Length > 0) return stored;
        Info(tracks, trackId, out var ti);
        return ti.Kind == TrackKind.Return ? Loc.F("common.return_n", tracks.GetReturnIndex(trackId) + 1)
             : ti.Kind == TrackKind.Group ? Loc.F("main.detail.group", trackId)
             : (ti.Kind == TrackKind.Instrument ? Loc.T("main.detail.inst") : Loc.T("main.detail.audio")) + trackId;
    }

    // "· instrument · MIDI from Inst 1 · PDC 2.7 ms" / "· audio · In Ext · Monitor In · PDC 0.0 ms".
    private static string Summary(TrackCollection tracks, AudioIo audio, int trackId)
    {
        var parts = new List<string>();
        if (trackId == tracks.Master.Id) parts.Add("master");
        else if (Info(tracks, trackId, out var ti))
        {
            if (ti.Kind == TrackKind.Return) parts.Add("return");
            else if (ti.Kind == TrackKind.Group) parts.Add("group");
            else if (ti.Kind == TrackKind.Instrument)
            {
                parts.Add("instrument");
                var sources = tracks.FindById(trackId)?.GetMidiSources() ?? [];
                if (sources.Length > 0) parts.Add(Loc.T("main.detail.midi_from") + string.Join(", ", sources.Select(src =>
                    Info(tracks, src, out _) ? Name(tracks, src) : Loc.T("common.removed_track"))));
            }
            else
            {
                parts.Add("audio");
                var input = RecordInputPick.Of(tracks, trackId);
                string source = input.Source switch
                {
                    0 => RecordInputPick.ShortLabel(audio, input.Input),
                    -1 => Loc.T("common.master"),
                    _ => Name(tracks, input.Source),
                };
                parts.Add(Loc.T("main.detail.in") + source);
                // A Master source stays silent while monitored (it would feed back).
                if (input.Source != -1 && tracks.FindById(trackId)?.Monitor == true)
                    parts.Add(Loc.T("main.detail.monitor_in"));
            }
        }
        double sr = audio.SampleRate;
        int lat = OrMaster(tracks, trackId)?.Devices.LatencySamples ?? 0;
        double ms = sr > 0 ? lat / sr * 1000.0 : 0;
        parts.Add(string.Format(NotaNum.Culture, Loc.T("main.detail.pdc_ms"), ms));
        return "· " + string.Join(" · ", parts);
    }
}
