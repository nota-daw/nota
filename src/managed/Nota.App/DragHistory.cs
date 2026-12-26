// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using Nota.Engine;

namespace Nota.App;

/// <summary>A value dragged while automation is recorded writes its lane as it moves, a handle on a graph one
/// for each of its values. The whole drag is one undo group then, so Esc takes back what it wrote with the
/// values. When something else changed meanwhile (a key, a tool, a knob on a controller), Esc puts back only
/// the drag's own lanes and keeps the rest. A take in progress keeps its own history and is left alone.</summary>
internal sealed class DragHistory
{
    private readonly TrackCollection _tracks;
    private readonly AutomationController _automation;
    private readonly EditHistory _history;
    private readonly Transport _transport;
    private readonly Recorder _recorder;
    private readonly Func<bool> _gone;                          // the engine was closed
    private readonly Action _changed;
    private Dictionary<int, List<Lane>> _before = [];           // every lane, by track
    private readonly Dictionary<AutomationAddress, AutomationPoint[]?> _written = [];   // this drag's lanes and what they held; null: it made the lane
    private ulong _edits;                                       // the engine's count when the hand last did something
    private bool _open, _others, _alone;

    private readonly record struct Lane(LaneSnapshot About, AutomationPoint[] Points);

    private DragHistory(TrackCollection tracks, AutomationController automation, EditHistory history, Transport transport, Recorder recorder,
        Func<bool> gone, Action changed)
        => (_tracks, _automation, _history, _transport, _recorder, _gone, _changed) = (tracks, automation, history, transport, recorder, gone, changed);

    /// <param name="changed">Runs after a drag was taken back: the engine's lanes are the ones from before it.</param>
    public static void Attach(WindowBindings bindings, TrackCollection tracks, AutomationController automation, EditHistory edits,
        Transport transport, Recorder recorder, Func<bool> gone, Action changed)
    {
        var history = new DragHistory(tracks, automation, edits, transport, recorder, gone, changed);
        bindings.Listen(history.Taken, h => ValueGrab.Taken += h, h => ValueGrab.Taken -= h);
        bindings.Listen(history.Moving, h => ValueGrab.Moving += h, h => ValueGrab.Moving -= h);
        bindings.Listen(history.Moved, h => ValueGrab.Moved += h, h => ValueGrab.Moved -= h);
        bindings.Listen(history.Cancelling, h => ValueGrab.Cancelling += h, h => ValueGrab.Cancelling -= h);
        bindings.Listen<Action<bool>>(history.Ended, h => ValueGrab.Ended += h, h => ValueGrab.Ended -= h);
        bindings.Listen<Action<Track, AutomationTarget, int, int, string>>(history.Writes,
            h => automation.WriteStarted += h, h => automation.WriteStarted -= h);
    }

    private void Taken()
    {
        _open = !_gone() && _automation.IsRecording && _transport.IsPlaying && !_recorder.IsRecording;
        if (!_open) return;
        _history.BeginGroup();
        _written.Clear();
        (_before, _edits, _others) = (Lanes(), _history.EditCount, false);
    }

    // Edits made between two moves are not the hand's.
    private void Moving() => _others |= _open && !_gone() && _history.EditCount != _edits;

    private void Moved()
    {
        if (_open && !_gone()) _edits = _history.EditCount;
    }

    // The control may begin its write with the press or only once it moves. A controller's comes from elsewhere.
    private void Writes(Track track, AutomationTarget target, int device, int parameter, string id)
    {
        if (!_open || !ValueGrab.ByHand) return;
        var address = new AutomationAddress(track.Id, target, device, parameter, id);
        int lane = address.FindLane(track.Automation);
        if (lane < 0) return;
        _written.TryAdd(address, _before.TryGetValue(track.Id, out var had) && had.Exists(l => address.Matches(l.About)) ? track.Automation.GetPoints(lane) : null);
    }

    // Before the value goes back and the gesture ends, which are edits too.
    private void Cancelling() => _alone = _open && !_others && !_gone() && _history.EditCount == _edits && OthersKept();

    private void Ended(bool cancelled)
    {
        if (!_open || _gone()) return;
        _open = false;
        if (!cancelled) { _history.EndGroup(); return; }
        if (!_alone || !_history.CancelGroup())   // a group inside another one takes nothing back
        {
            foreach (var (address, points) in _written.Reverse()) PutBack(address, points);
            if (!_alone) _history.EndGroup();
        }
        Dispatcher.UIThread.Post(_changed);   // not under the control that is letting go
    }

    private void PutBack(AutomationAddress address, AutomationPoint[]? held)
    {
        if (_tracks.FindById(address.TrackId)?.Automation is not { } lanes) return;
        int lane = address.FindLane(lanes);
        if (lane < 0) return;
        if (held is { } points) lanes.SetPoints(lane, points);
        else if (lane == lanes.Count - 1) lanes.Remove(lane);
        else lanes.SetPoints(lane, []);   // removing it would shift the ones a controller may still be writing
    }

    // A controller's write that was already under way changes points without counting as an edit, and in a loop not
    // even their number.
    private bool OthersKept()
    {
        var now = Lanes();
        return now.Count == _before.Count && now.All(t => _before.TryGetValue(t.Key, out var had) && Same(Others(t.Key, had), Others(t.Key, t.Value)));
    }

    private static bool Same(List<Lane> before, List<Lane> now)
        => before.Count == now.Count && before.Zip(now).All(p => p.First.About == p.Second.About && p.First.Points.AsSpan().SequenceEqual(p.Second.Points));

    private List<Lane> Others(int track, List<Lane> lanes)
        => lanes.FindAll(l => !_written.Keys.Any(own => own.TrackId == track && own.Matches(l.About)));

    private Dictionary<int, List<Lane>> Lanes()
    {
        static List<Lane> Read(AutomationLanes lanes) => [.. LaneSnapshot.Read(lanes).Select((about, i) => new Lane(about, lanes.GetPoints(i)))];
        var all = new Dictionary<int, List<Lane>> { [_tracks.Master.Id] = Read(_tracks.Master.Automation) };
        for (int i = 0; i < _tracks.Count; i++)
            if (_tracks.At(i) is { } track) all[track.Id] = Read(track.Automation);
        return all;
    }
}
