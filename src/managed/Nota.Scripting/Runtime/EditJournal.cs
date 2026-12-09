// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Settings engine undo does not cover — mute, solo, arm, sends, bypass, monitoring and the
// transport (research R4). Before a run first writes one, the old value is kept; a reverted
// run writes it back. UI thread only.

using System.Text.Json;
using Nota.Application;

namespace Nota.Scripting.Runtime;

public sealed class EditJournal(IAudioEngine engine)
{
    private readonly Dictionary<(string Kind, int A, int B), Action> _restore = [];
    private readonly List<(string Kind, int A, int B)> _order = [];

    /// <summary>The catalogue operations whose effect this journal keeps (by MCP name).</summary>
    public static readonly IReadOnlySet<string> Covered = new HashSet<string>(StringComparer.Ordinal)
    {
        "set_track_mute", "set_track_solo", "set_track_arm", "set_send", "set_device_bypass",
        "set_track_monitor", "play", "stop", "set_loop", "set_tempo",
    };

    public bool IsEmpty => _order.Count == 0;

    /// <summary>Keep what <paramref name="tool"/> is about to change, the first time it changes it.</summary>
    public void BeforeCall(string tool, JsonElement args)
    {
        int track = Int(args, "trackId");
        switch (tool)
        {
            case "set_track_mute" when Info(track) is { } i:
                Keep(("mute", track, 0), () => engine.SetTrackMute(track, i.Muted != 0)); break;
            case "set_track_solo" when Info(track) is { } i:
                Keep(("solo", track, 0), () => engine.SetTrackSolo(track, i.Soloed != 0)); break;
            case "set_track_arm" when Info(track) is { } i:
                Keep(("arm", track, 0), () => engine.SetTrackArmed(track, i.Armed != 0)); break;
            case "set_send":
            {
                int bus = Int(args, "returnBus");
                float level = engine.GetTrackSend(track, bus);
                Keep(("send", track, bus), () => engine.SetTrackSend(track, bus, level));
                break;
            }
            case "set_device_bypass":
            {
                int device = Int(args, "deviceIndex");
                bool was = engine.DeviceBypassed(track, device);
                Keep(("bypass", track, device), () => engine.SetDeviceBypassed(track, device, was));
                break;
            }
            case "set_track_monitor":
            {
                bool was = engine.GetTrackMonitor(track);
                Keep(("monitor", track, 0), () => engine.SetTrackMonitor(track, was));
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

    /// <summary>Write every kept value back, newest first; a target that is gone is skipped.</summary>
    public void Revert()
    {
        for (int i = _order.Count - 1; i >= 0; i--)
        {
            try { _restore[_order[i]](); }
            catch (Exception) { }   // the track or device is gone: nothing to put back
        }
        Clear();
    }

    public void Clear()
    {
        _restore.Clear();
        _order.Clear();
    }

    private void Keep((string, int, int) key, Action restore)
    {
        if (_restore.ContainsKey(key)) return;
        _restore[key] = restore;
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
