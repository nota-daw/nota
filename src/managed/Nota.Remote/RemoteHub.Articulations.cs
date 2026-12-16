// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application.Articulations;

namespace Nota.Remote;

public sealed partial class RemoteHub
{
    private sealed record LoadedMap(string Json, ArticulationMap Map, Guid Revision);
    private Dictionary<int, LoadedMap> _maps = new();
    private bool _mapsFresh;

    // Only scan while a controller is on CC. Reuse parsed maps until the desktop edits them.
    private void RefreshMaps()
    {
        var next = new Dictionary<int, LoadedMap>();
        foreach (var row in _tracks)
        {
            if (row.Kind is not ("inst" or "drum")) continue;
            var json = _engine.Tracks.FindById(row.Id)?.GetArticulationMapJson();
            if (json is null) continue;
            if (_maps.TryGetValue(row.Id, out var saved) && saved.Json == json)
                next[row.Id] = saved;
            else if (ArticulationMapFile.Read(json, "").Map is { } map)
                next[row.Id] = new(json, map, Guid.NewGuid());
        }
        _maps = next;
        _mapsFresh = true;
    }

    private string Revision(LoadedMap map, (int Count, int Articulation, int Revision) notes)
        => $"{_engine.ProjectGeneration}:{map.Revision:N}:{notes.Revision}";

    private string BuildArticulations(IRemoteHost host, RemoteClient c) => Json(w =>
    {
        int track = c.TrackId;
        w.WriteString("t", "art");
        w.WriteNumber("id", track);
        w.WriteStartArray("maps");
        bool control = Access() == RemoteAccess.Control;
        if (control)
        {
            if (!_mapsFresh) RefreshMaps();
            foreach (var row in _tracks)
            {
                if (!_maps.TryGetValue(row.Id, out var loaded)) continue;
                w.WriteStartObject();
                w.WriteNumber("id", row.Id);
                w.WriteString("track", row.Name);
                w.WriteString("name", loaded.Map.Name);
                w.WriteEndObject();
            }
        }
        w.WriteEndArray();
        if (!control || !_maps.TryGetValue(track, out var active)) return;
        var selection = host.SelectedNotes(track);
        w.WriteNumber("count", selection.Count);
        w.WriteNumber("current", selection.Articulation);
        w.WriteString("revision", Revision(active, selection));
        w.WriteStartArray("items");
        foreach (var a in active.Map.Articulations.Where(a => a.Enabled))
        {
            w.WriteStartObject();
            w.WriteNumber("id", a.Id);
            w.WriteString("name", a.Name);
            w.WriteString("color", host.ArticulationColor(a));
            w.WriteBoolean("default", a.Id == active.Map.DefaultArticulationId);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    });

    private void ApplyArticulation(IRemoteHost host, RemoteClient c, RemoteCommand cmd)
    {
        int track = c.TrackId;
        if (c.Screen != "CC" || track <= 0 || cmd.Id != track) return;
        var notes = host.SelectedNotes(track);
        if (notes.Count == 0 || !_maps.TryGetValue(track, out var loaded) ||
            cmd.S != Revision(loaded, notes) ||
            _engine.Tracks.FindById(track)?.GetArticulationMapJson() != loaded.Json ||
            (cmd.I != 0 && loaded.Map.Find(cmd.I) is not { Enabled: true }))
        {
            _mapsFresh = false;
            Toast(c, "Check the track, articulation map and selected notes in Nota.");
            return;
        }
        if (notes.Articulation != cmd.I && !host.AssignArticulation(track, cmd.I))
            Toast(c, "Select editable notes in the piano roll.");
        c.SentScreenState = null;
    }
}
