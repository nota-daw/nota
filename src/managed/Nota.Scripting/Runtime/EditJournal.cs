// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Settings engine undo does not cover — mute, solo, arm, bypass, monitoring and the
// transport (research R4). Before a run first writes one, the old value is kept; a reverted
// run writes it back. A listener's journal (step 2, research R5) also keeps the values it moves —
// volume, pan, sends, device parameters, macros — and the value it last wrote, so Restore on stop can
// leave alone a target the user moved meanwhile (FR-013a); a track's colour and name are kept the
// same way, so a listener may recolour or rename on selection. UI thread only.

using System.Text.Json;
using Nota.Engine;

namespace Nota.Scripting.Runtime;

public sealed class EditJournal(TrackCollection tracks, Transport transport, Mixer mixer)
{
    // A kept target: how to put it back and, for a value, how to read it (a number or a name)
    // and the value the script last left there.
    private sealed class Entry(Action restore, Func<object>? read)
    {
        public Action Restore = restore;
        public readonly Func<object>? Read = read;
        public object? Last;
    }

    // Two readings of one target are the same value (numbers to within a rounding).
    private static bool Same(object a, object b) =>
        a is float x && b is float y ? Math.Abs(x - y) <= 1e-5f : Equals(a, b);

    private readonly Dictionary<(string Kind, int A, int B), Entry> _entries = [];
    private readonly List<(string Kind, int A, int B)> _order = [];
    private readonly List<(string Kind, int A, int B)> _lastKeys = [];

    /// <summary>The catalogue operations whose effect this journal keeps (by MCP name).</summary>
    public static readonly IReadOnlySet<string> Covered = new HashSet<string>(StringComparer.Ordinal)
    {
        "set_track_mute", "set_track_solo", "set_track_arm", "set_device_bypass",
        "set_track_monitor", "play", "stop", "set_loop", "set_tempo",
    };

    /// <summary>Also kept for a listener's Restore on stop: values engine undo would cover in a
    /// run, but a listener's edits leave no undo step.</summary>
    public static readonly IReadOnlySet<string> Restorable = new HashSet<string>(Covered.Concat(
        ["set_track_volume", "set_track_pan", "set_send", "set_device_params", "set_macro", "set_master_volume",
            "set_track_color", "rename_track"]), StringComparer.Ordinal);

    public bool IsEmpty => _order.Count == 0;

    /// <summary>Keep what <paramref name="tool"/> is about to change, the first time it changes it.</summary>
    public void BeforeCall(string tool, JsonElement args)
    {
        int trackId = Int(args, "trackId");
        var track = tracks.FindById(trackId);
        _lastKeys.Clear();
        switch (tool)
        {
            case "set_track_volume" when Info(track) is not null:
                KeepValue(("volume", trackId, 0), () => Info(track)?.Volume ?? float.NaN, v => track!.SetVolume(v)); break;
            case "set_track_pan" when Info(track) is not null:
                KeepValue(("pan", trackId, 0), () => Info(track)?.Pan ?? float.NaN, v => track!.SetPan(v)); break;
            case "set_device_params":
                KeepDevice(args); break;
            case "set_macro" when track is not null:
            {
                int macro = Int(args, "macro");
                KeepValue(("macro", trackId, macro), () => track.Rack.GetMacro(macro), v => track.Rack.SetMacro(macro, v));
                break;
            }
            case "set_track_color" when track is not null:
                KeepValue(("color", trackId, 0), () => track.ColorIndex, v => track.ColorIndex = (int)v); break;
            case "rename_track" when track is not null:
                // A name the user types meanwhile is the one Restore keeps, as with a value.
                KeepRead(("name", trackId, 0), () => track.Name, v => track.Name = (string)v); break;
            case "set_master_volume":
                KeepValue(("master", 0, 0), () => mixer.MasterVolume, mixer.SetMasterVolume); break;
            case "set_track_mute" or "set_track_solo" when Info(track) is not null:
                // Two values, so that a hand edit of one leaves the other to be put back.
                if (tool == "set_track_mute" || Has(args, "solo"))
                    KeepRead(("mix", trackId, 0), () => track!.CaptureMuteSolo(),
                        v => track!.ApplyMuteSolo((TrackMuteSolo)v));
                if (tool == "set_track_solo" && Has(args, "safe"))
                    KeepValue(("soloSafe", trackId, 0), () => track!.IsSoloSafe ? 1 : 0, v => track!.SetSoloSafe(v != 0));
                break;
            case "set_track_arm" when Info(track) is not null:
                KeepValue(("arm", trackId, 0), () => Info(track)?.IsArmed == true ? 1f : 0f, v => track!.SetArmed(v != 0)); break;
            case "set_send" when track is not null:
            {
                // By its return, whose bus can change before the value goes back (specs/166).
                int returnId = ReturnOnBus(Int(args, "returnBus"));
                if (returnId < 0) break;
                KeepValue(("send", trackId, returnId), () => track.GetSend(tracks.GetReturnIndex(returnId)),
                    v => { if (tracks.GetReturnIndex(returnId) is >= 0 and var bus) track.SetSend(bus, v); });
                break;
            }
            case "set_device_bypass" when track is not null:
            {
                int device = Int(args, "deviceIndex");
                KeepValue(("bypass", trackId, device), () => track.Devices.IsAudioEffectBypassed(device) ? 1 : 0,
                    v => track.Devices.SetAudioEffectBypassed(device, v != 0));
                break;
            }
            case "set_track_monitor" when track is not null:
            {
                KeepValue(("monitor", trackId, 0), () => track.Monitor ? 1 : 0,
                    v => track.Monitor = v != 0);
                break;
            }
            case "play" or "stop":
            {
                bool was = transport.IsPlaying;
                Keep(("transport", 0, 0), () =>
                {
                    if (transport.IsPlaying == was) return;
                    if (was) transport.Play(); else transport.Stop();
                });
                break;
            }
            case "set_loop":
            {
                bool on = transport.LoopEnabled;
                double start = transport.LoopStart, end = transport.LoopEnd;
                Keep(("loop", 0, 0), () => transport.SetLoop(on, start, end));
                break;
            }
            case "set_tempo":
            {
                double bpm = transport.Bpm;
                bool automated = transport.IsTempoAutomated;
                Keep(("tempo", 0, 0), () =>
                {
                    if (automated) transport.ReenableTempoAutomation();   // the call took the tempo over
                    else if (!transport.IsTempoAutomated && transport.Bpm != bpm) transport.SetBpm(bpm);
                });
                break;
            }
        }
    }

    /// <summary>After the call: note the value it left, so a later hand edit can be told apart.</summary>
    public void AfterCall()
    {
        foreach (var key in _lastKeys)
        {
            if (!_entries.TryGetValue(key, out var e) || e.Read is null) continue;
            try { e.Last = e.Read(); }
            catch (Exception) { e.Last = null; }
        }
    }

    /// <summary>Take the values as they are now as the script's own (a failed run was put back).</summary>
    public void Resync()
    {
        foreach (var e in _entries.Values)
        {
            if (e.Read is null) continue;
            try { e.Last = e.Read(); }
            catch (Exception) { e.Last = null; }
        }
    }

    /// <summary>Write every kept value back, newest first; a target that is gone is skipped. With
    /// <paramref name="sparingUserEdits"/>, a value that is no longer what the script last wrote
    /// was moved by hand meanwhile: it stays as the user left it (FR-013a).</summary>
    public void Revert(bool sparingUserEdits = false)
    {
        for (int i = _order.Count - 1; i >= 0; i--)
        {
            var e = _entries[_order[i]];
            try
            {
                if (sparingUserEdits && e.Read is not null && e.Last is { } last && !Same(e.Read(), last)) continue;
                e.Restore();
            }
            catch (Exception) { }   // the track or device is gone: nothing to put back
        }
        Clear();
    }

    // The outer run owns the first value captured across all successful nested calls.
    internal void Absorb(EditJournal child)
    {
        foreach (var key in child._order)
        {
            var entry = child._entries[key];
            if (_entries.TryAdd(key, entry)) _order.Add(key);
            else _entries[key].Last = entry.Last;
        }
    }

    public void Clear()
    {
        _entries.Clear();
        _order.Clear();
        _lastKeys.Clear();
    }

    private void Keep((string, int, int) key, Action restore)
    {
        _lastKeys.Add(key);
        if (_entries.ContainsKey(key)) return;
        _entries[key] = new Entry(restore, null);
        _order.Add(key);
    }

    // A value target: the first value is kept. When it is no longer what the script last wrote,
    // the user moved it meanwhile: that value is the one to put back from now on (FR-013a).
    private void KeepValue((string, int, int) key, Func<float> read, Action<float> write) =>
        KeepRead(key, () => read(), v => write((float)v));

    private void KeepRead((string, int, int) key, Func<object> read, Action<object> write)
    {
        _lastKeys.Add(key);
        object now = read();
        if (_entries.TryGetValue(key, out var e))
        {
            if (e.Last is { } last && !Same(now, last)) e.Restore = () => write(now);
            return;
        }
        _entries[key] = new Entry(() => write(now), read);
        _order.Add(key);
    }

    // set_device_params may write any parameter of the device (a profile's values map onto several), so
    // every parameter of the addressed device is kept: effects, instruments, plug-ins and rack chain devices.
    private void KeepDevice(JsonElement args)
    {
        if (!args.TryGetProperty("device", out var d) || d.ValueKind != JsonValueKind.Object) return;
        Nota.Mcp.Devices.DeviceRef? device;
        try { device = d.Deserialize<Nota.Mcp.Devices.DeviceRef>(Web); }
        catch (JsonException) { return; }   // the tool refuses it too, before writing
        if (device is null || Nota.Mcp.Devices.DeviceParameters.For(tracks, device) is not { } parameters) return;
        var r = device.Rack;
        string where = $"device:{device.Chain}:{device.Index}:{r?.Chain}:{r?.Kind}:{r?.Slot}";
        for (int p = 0, n = parameters.Count; p < n; p++)
        {
            int param = p;
            KeepValue((where, device.Track, param), () => Nota.Mcp.Devices.DeviceParameters.For(tracks, device)?.Get(param) ?? float.NaN,
                v => Nota.Mcp.Devices.DeviceParameters.For(tracks, device)?.Set(param, v));
        }
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private int ReturnOnBus(int bus)
    {
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var t) && t.Kind == TrackKind.Return && tracks.GetReturnIndex(t.Id) == bus) return t.Id;
        return -1;
    }

    private static TrackSnapshot? Info(Track? track) =>
        track is not null && track.TryGetSnapshot(out var info) ? info : null;

    private static bool Has(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null;

    private static int Int(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt32(out int n) ? n : -1;
}
