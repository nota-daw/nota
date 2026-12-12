// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Settings engine undo does not cover — mute, solo, arm, sends, bypass, monitoring and the
// transport (research R4). Before a run first writes one, the old value is kept; a reverted
// run writes it back. A listener's journal (step 2, research R5) also keeps the values it moves —
// volume, pan, device parameters, macros — and the value it last wrote, so Restore on stop can
// leave alone a target the user moved meanwhile (FR-013a). UI thread only.

using System.Text.Json;
using Nota.Application;

namespace Nota.Scripting.Runtime;

public sealed class EditJournal(IAudioEngine engine)
{
    private sealed class Entry(Action restore, Func<float>? read, Action<float>? write)
    {
        public Action Restore = restore;
        public readonly Func<float>? Read = read;
        public readonly Action<float>? Write = write;
        public float? Last;
    }

    private readonly Dictionary<(string Kind, int A, int B), Entry> _entries = [];
    private readonly List<(string Kind, int A, int B)> _order = [];
    private (string Kind, int A, int B)? _lastKey;

    /// <summary>The catalogue operations whose effect this journal keeps (by MCP name).</summary>
    public static readonly IReadOnlySet<string> Covered = new HashSet<string>(StringComparer.Ordinal)
    {
        "set_track_mute", "set_track_solo", "set_track_arm", "set_send", "set_device_bypass",
        "set_track_monitor", "play", "stop", "set_loop", "set_tempo",
    };

    /// <summary>Also kept for a listener's Restore on stop: values engine undo would cover in a
    /// run, but a listener's edits leave no undo step.</summary>
    public static readonly IReadOnlySet<string> Restorable = new HashSet<string>(Covered.Concat(
        ["set_track_volume", "set_track_pan", "set_device_param", "set_macro", "set_master_volume"]), StringComparer.Ordinal);

    public bool IsEmpty => _order.Count == 0;

    /// <summary>Keep what <paramref name="tool"/> is about to change, the first time it changes it.</summary>
    public void BeforeCall(string tool, JsonElement args)
    {
        int track = Int(args, "trackId");
        _lastKey = null;
        switch (tool)
        {
            case "set_track_volume" when Info(track) is not null:
                KeepValue(("volume", track, 0), () => Info(track)?.Volume ?? float.NaN, v => engine.SetTrackVolume(track, v)); break;
            case "set_track_pan" when Info(track) is not null:
                KeepValue(("pan", track, 0), () => Info(track)?.Pan ?? float.NaN, v => engine.SetTrackPan(track, v)); break;
            case "set_device_param":
            {
                int device = Int(args, "deviceIndex"), param = Int(args, "paramIndex");
                KeepValue(("param", track, device * 4096 + param), () => engine.DeviceGetParam(track, device, param),
                    v => engine.DeviceSetParam(track, device, param, v));
                break;
            }
            case "set_macro":
            {
                int macro = Int(args, "macro");
                KeepValue(("macro", track, macro), () => engine.RackMacroGet(track, macro), v => engine.RackMacroSet(track, macro, v));
                break;
            }
            case "set_master_volume":
                KeepValue(("master", 0, 0), () => engine.MasterVolume, engine.SetMasterVolume); break;
            case "set_track_mute" when Info(track) is not null:
                KeepValue(("mute", track, 0), () => Info(track)?.Muted ?? float.NaN, v => engine.SetTrackMute(track, v != 0)); break;
            case "set_track_solo" when Info(track) is not null:
                KeepValue(("solo", track, 0), () => Info(track)?.Soloed ?? float.NaN, v => engine.SetTrackSolo(track, v != 0)); break;
            case "set_track_arm" when Info(track) is not null:
                KeepValue(("arm", track, 0), () => Info(track)?.Armed ?? float.NaN, v => engine.SetTrackArmed(track, v != 0)); break;
            case "set_send":
            {
                int bus = Int(args, "returnBus");
                KeepValue(("send", track, bus), () => engine.GetTrackSend(track, bus), v => engine.SetTrackSend(track, bus, v));
                break;
            }
            case "set_device_bypass":
            {
                int device = Int(args, "deviceIndex");
                KeepValue(("bypass", track, device), () => engine.DeviceBypassed(track, device) ? 1 : 0,
                    v => engine.SetDeviceBypassed(track, device, v != 0));
                break;
            }
            case "set_track_monitor":
            {
                KeepValue(("monitor", track, 0), () => engine.GetTrackMonitor(track) ? 1 : 0,
                    v => engine.SetTrackMonitor(track, v != 0));
                break;
            }
            case "play" or "stop":
            {
                bool was = engine.IsPlaying;
                Keep(("transport", 0, 0), () =>
                {
                    if (engine.IsPlaying == was) return;
                    if (was) engine.Play(); else engine.StopTransport();
                });
                break;
            }
            case "set_loop":
            {
                bool on = engine.LoopEnabled;
                double start = engine.LoopStart, end = engine.LoopEnd;
                Keep(("loop", 0, 0), () => engine.SetLoop(on, start, end));
                break;
            }
            case "set_tempo":
            {
                double bpm = engine.Bpm;
                Keep(("tempo", 0, 0), () => { if (!engine.IsTempoAutomated && engine.Bpm != bpm) engine.SetBpm(bpm); });
                break;
            }
        }
    }

    /// <summary>After the call: note the value it left, so a later hand edit can be told apart.</summary>
    public void AfterCall()
    {
        if (_lastKey is not { } key || !_entries.TryGetValue(key, out var e) || e.Read is null) return;
        try { e.Last = e.Read(); }
        catch (Exception) { e.Last = null; }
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
                if (sparingUserEdits && e.Read is not null && e.Last is { } last && Math.Abs(e.Read() - last) > 1e-5f) continue;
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
        _lastKey = null;
    }

    private void Keep((string, int, int) key, Action restore)
    {
        _lastKey = key;
        if (_entries.ContainsKey(key)) return;
        _entries[key] = new Entry(restore, null, null);
        _order.Add(key);
    }

    // A value target: the first value is kept. When it is no longer what the script last wrote,
    // the user moved it meanwhile: that value is the one to put back from now on (FR-013a).
    private void KeepValue((string, int, int) key, Func<float> read, Action<float> write)
    {
        _lastKey = key;
        float now = read();
        if (_entries.TryGetValue(key, out var e))
        {
            if (e.Last is { } last && Math.Abs(now - last) > 1e-5f) e.Restore = () => write(now);
            return;
        }
        _entries[key] = new Entry(() => write(now), read, write);
        _order.Add(key);
    }

    private NotaTrackInfo? Info(int trackId)
    {
        int n = engine.TrackCount;
        for (int i = 0; i < n; i++)
            if (engine.TryGetTrackInfo(i, out var info) && info.Id == trackId) return info;
        return null;
    }

    private static int Int(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt32(out int n) ? n : -1;
}
