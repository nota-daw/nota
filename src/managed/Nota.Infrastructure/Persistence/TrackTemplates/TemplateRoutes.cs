// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Infrastructure;

internal static class TemplateRoutes
{
    private enum Route { Input, Output, Sidechain, Modulation }

    private static string Reason(string name, bool ambiguous) => ambiguous
        ? Loc.F("track_templates.ambiguous", name) : Loc.F("track_templates.missing", name);

    public static void ResolveRoles(ProjectDocument doc, MidiIo midi, List<string> warnings)
    {
        var roles = midi.GetRoles();
        foreach (var row in doc.Tracks)
        {
            if (row.Instrument?.ExternalMidi is not { RoleId: { Length: > 0 } id } output) continue;
            string name = doc.MidiOutputRoles?.FirstOrDefault(r => r.Id == id)?.Name ?? id;
            var matches = roles.Where(r => r.Id == id).ToArray();
            if (matches.Length == 0) matches = roles.Where(r => r.Name == name).ToArray();
            if (matches.Length == 1)
                output.RoleId = matches[0].Id;
            else
            {
                output.RoleId = output.OutputUid = output.OutputName = null;
                warnings.Add(Loc.F("track_templates.midi_role", row.Name, Reason(name, matches.Length > 1)));
            }
        }
        // Restore resolves by role ID. Never apply a template's port bindings to the destination.
        doc.MidiOutputRoles = roles.Select(r => new MidiOutputRoleDto
            { Id = r.Id, Name = r.Name, OutputUid = r.OutputUid, OutputName = r.OutputName }).ToList();
    }

    public static Track?[] Resolve(ProjectDocument document, ExternalTrack[] endpoints,
        TrackCollection tracks, List<string> warnings)
    {
        var rows = TemplateCapture.Snapshot(tracks);
        var candidates = rows.Select(r => new TemplateTrack(r.Info.Id, r.Track.Name, r.Info.Kind, r.Info.GroupId)).ToArray();
        var reasons = new string[endpoints.Length];
        var resolved = new Track?[endpoints.Length];
        var buses = new Dictionary<int, int>();
        for (int i = 0; i < endpoints.Length; i++)
        {
            var endpoint = endpoints[i];
            var match = TemplateRouting.Match(candidates, endpoint.Name, endpoint.Kind);
            if (match.Id is not int id)
            {
                reasons[i] = Reason(endpoint.Name, match.Ambiguous);
                continue;
            }
            resolved[i] = tracks.FindById(id);
            if (endpoint.Kind == TrackKind.Return) buses[endpoint.Bus] = tracks.GetReturnIndex(id);
        }
        foreach (var track in document.Tracks)
        {
            bool Missing(int index, Route route = Route.Input)
            {
                if (index < document.Tracks.Count) return false;
                int key = index - document.Tracks.Count;
                if (key >= endpoints.Length) throw new InvalidDataException();
                if (resolved[key] is not null) return false;
                warnings.Add(route switch
                {
                    Route.Output => Loc.F("track_templates.master", track.Name, reasons[key]),
                    Route.Sidechain => Loc.F("track_templates.sidechain", track.Name, reasons[key]),
                    Route.Modulation => Loc.F("track_templates.cv", track.Name, reasons[key]),
                    _ => Loc.F("track_templates.input", track.Name, reasons[key])
                });
                return true;
            }

            if (track.MainOutput is int destination && Missing(destination, Route.Output)) track.MainOutput = -2;
            if (track.RecordInput >= 2 && Missing(track.RecordInput - 2))
            {
                track.RecordInput = 0;
                track.Monitor = false;
                track.Armed = false;
            }
            if (Missing(track.MidiFrom)) track.MidiFrom = -1;
            track.MidiFromTracks?.RemoveAll(i => Missing(i));
            if (track.Instrument is { } instrument && Missing(instrument.SidechainSource, Route.Sidechain))
                instrument.SidechainSource = -1;
            foreach (var device in track.Devices)
                if (Missing(device.SidechainSource, Route.Sidechain)) device.SidechainSource = -1;
            track.NestedSidechains?.RemoveAll(n => Missing(n.Source, Route.Sidechain));
            track.CvLinks.RemoveAll(link => Missing(link.TargetTrack, Route.Modulation));
            RemapSends(track, document.Tracks.Count, buses, endpoints, reasons, warnings);
        }
        return resolved;
    }

    private static void RemapSends(TrackDto track, int trackCount, Dictionary<int, int> buses, ExternalTrack[] endpoints,
        string[] reasons, List<string> warnings)
    {
        var levels = new float[track.Sends.Length];
        var lanes = track.Automation.Where(l => l.Target == (int)AutomationTarget.Send).ToList();
        // Send lanes index the combined track list. Only static levels use bus numbers.
        int SourceBus(AutomationLaneDto lane)
        {
            if (lane.ReturnTrack is not int index) return -1;
            int slot = index - trackCount;
            return slot >= 0 && slot < endpoints.Length && endpoints[slot].Kind == TrackKind.Return
                ? endpoints[slot].Bus : -1;
        }
        for (int i = 0; i < levels.Length; i++)
        {
            if (buses.TryGetValue(i, out int mapped) && mapped >= 0 && mapped < levels.Length)
                levels[mapped] = track.Sends[i];
            else if (track.Sends[i] != 0 || lanes.Any(l => SourceBus(l) == i))
            {
                int slot = Array.FindIndex(endpoints, e => e.Kind == TrackKind.Return && e.Bus == i);
                warnings.Add(Loc.F("track_templates.send", track.Name, slot < 0 ? Reason(i.ToString(), false) : reasons[slot]));
            }
        }
        foreach (var lane in lanes)
        {
            if (!buses.TryGetValue(SourceBus(lane), out int bus) || bus < 0) track.Automation.Remove(lane);
        }
        track.Sends = levels;
    }
}
