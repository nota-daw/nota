// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The events scripts listen to (specs/127 T060, contracts/script-api.md § on). The app calls
// Tick on its UI position timer: the hub reads the transport, the bar and beat, the section,
// the tempo and the macros and parameters some listener filters on, and raises what changed.
// MIDI, selection and launches are published by the app as they happen. Only events a listener
// wants are worked out (Interest), so with no listeners a tick reads nothing. UI thread.

using System.Text.Json.Nodes;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.Scripting.Events;

public sealed class EventHub(TrackCollection tracks, Transport transport)
{
    private readonly HashSet<string> _interest = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Kind, int Track, int Device, int Param), (int Refs, float Value)> _watched = new();
    private bool _playing;
    private int _bar = -1, _beat = -1, _section = -2;
    private double _bpm = double.NaN;

    /// <summary>An event and its payload, raised on the UI thread.</summary>
    public event Action<string, JsonObject>? Raised;

    /// <summary>The project's time signature when it has no meter markers (the app reads it
    /// from the transport); 4/4 when unset.</summary>
    public Func<(int Numerator, int Denominator)>? TimeSignature { get; set; }

    /// <summary>Events raised so far (tests, the status line).</summary>
    public long Count { get; private set; }

    /// <summary>Which events listeners want; set by the listener sessions.</summary>
    public void SetInterest(IEnumerable<string> kinds)
    {
        _interest.Clear();
        foreach (var k in kinds) _interest.Add(k);
    }

    public bool Wants(string kind) => _interest.Contains(kind);

    /// <summary>A macro or parameter a listener filters on: polled on each tick while watched.</summary>
    public void Watch(string kind, int track, int device, int param)
    {
        var key = (kind, track, device, param);
        _watched[key] = _watched.TryGetValue(key, out var w) ? (w.Refs + 1, w.Value) : (1, Read(key) ?? float.NaN);
    }

    public void Unwatch(string kind, int track, int device, int param)
    {
        var key = (kind, track, device, param);
        if (!_watched.TryGetValue(key, out var w)) return;
        if (w.Refs <= 1) _watched.Remove(key);
        else _watched[key] = (w.Refs - 1, w.Value);
    }

    public void ClearWatches() => _watched.Clear();

    public void Publish(string kind, JsonObject payload)
    {
        if (!_interest.Contains(kind)) return;
        Count++;
        Raised?.Invoke(kind, payload);
    }

    /// <summary>Read the transport and the watched values; raise what changed.</summary>
    public void Tick()
    {
        if (_interest.Count == 0) return;
        bool playing = transport.IsPlaying;
        double pos = transport.PositionBeats;
        if (playing != _playing)
        {
            _playing = playing;
            _bar = _beat = -1;
            _section = -2;
            Publish(playing ? "transportStart" : "transportStop", new JsonObject { ["beat"] = pos });
        }
        if (playing && (Wants("bar") || Wants("beat")))
        {
            var markers = transport.GetMeterMarkers();
            if (markers.Length == 0)
            {
                var (num, den) = TimeSignature?.Invoke() ?? (4, 4);
                markers = [new MeterMarker(0, Math.Max(1, num), Math.Max(1, den))];
            }
            var grid = new MeterGrid(markers);
            int bar = grid.BarAtBeat(pos);
            var region = grid.AtBeat(pos);
            int beat = (int)Math.Floor(Math.Max(0, pos - grid.BeatAtBar(bar)) / region.BeatLength + 1e-9);
            bool newBar = bar != _bar;
            if (newBar)
            {
                _bar = bar;
                Publish("bar", new JsonObject { ["bar"] = bar + 1, ["beat"] = beat + 1 });
            }
            if (beat != _beat || newBar)
            {
                _beat = beat;
                Publish("beat", new JsonObject { ["bar"] = bar + 1, ["beat"] = beat + 1 });
            }
        }
        if (playing && Wants("section")) TickSection(pos);
        if (Wants("tempo"))
        {
            double bpm = transport.Bpm;
            if (!double.IsNaN(_bpm) && Math.Abs(bpm - _bpm) > 1e-6) Publish("tempo", new JsonObject { ["bpm"] = bpm });
            _bpm = bpm;
        }
        if (_watched.Count > 0) TickValues();
    }

    private void TickSection(double pos)
    {
        var sections = transport.GetSections();
        int at = -1;
        for (int i = 0; i < sections.Count; i++)
            if (pos >= sections[i].StartBeat && pos < sections[i].StartBeat + sections[i].LengthBeats) { at = i; break; }
        if (at == _section) return;
        if (_section >= 0 && _section < sections.Count)
            Publish("section", new JsonObject { ["name"] = sections[_section].Name, ["index"] = _section, ["entering"] = false });
        _section = at;
        if (at >= 0)
            Publish("section", new JsonObject { ["name"] = sections[at].Name, ["index"] = at, ["entering"] = true });
    }

    private void TickValues()
    {
        foreach (var key in _watched.Keys.ToList())
        {
            if (Read(key) is not { } v) continue;
            var (refs, last) = _watched[key];
            if (!float.IsNaN(last) && Math.Abs(v - last) < 1e-6f) continue;
            _watched[key] = (refs, v);
            if (float.IsNaN(last)) continue;   // the first reading is the baseline
            Publish(key.Kind, new JsonObject { ["track"] = key.Track, ["device"] = key.Device, ["param"] = key.Param, ["value"] = v });
        }
    }

    private float? Read((string Kind, int Track, int Device, int Param) key)
    {
        try
        {
            if (tracks.FindById(key.Track) is not { } track) return null;
            return key.Kind == "macro"
                ? track.Rack.GetMacro(key.Param)
                : track.Devices.GetAudioEffectParameter(key.Device, key.Param);
        }
        catch (Exception) { return null; }   // the track or device is gone
    }
}
