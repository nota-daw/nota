// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One wiring for every send control (specs/069, specs/166): the arrangement header, the Mixer
// window, the Session mixer, the Devices panel's Sends card and Modular's route inspector. A
// gesture is one undo step and records or overrides the send's automation lane, as Volume does.
// The control belongs to a return, not to a bus: the bus is looked up at every move, so a return
// deleted under the hand never passes the move on to the one that took its place.

using System;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

/// <summary>The send a control drives: the sending track and the return, by track id.</summary>
public readonly record struct SendTarget(int TrackId, int ReturnId);

internal static class SendControl
{
    public static void Attach(Knob knob, TrackCollection tracks, Mixer? mixer, Track track, int bus, Action<double>? changed = null)
    {
        var send = new SendGesture(tracks, mixer, track, bus);
        knob.GestureBegin += send.Begin;
        knob.ValueChanged += v => { if (send.Set(v)) changed?.Invoke(v); };
        knob.GestureEnd += send.End;
        AutomationMarker.SetSendTarget(knob, send.Target);
    }

    public static void Attach(MiniFader fader, TrackCollection tracks, Mixer? mixer, Track track, int bus)
    {
        var send = new SendGesture(tracks, mixer, track, bus);
        fader.GestureBegin += send.Begin;
        fader.ValueChanged += v => send.Set(v);
        fader.GestureEnd += send.End;
        AutomationMarker.SetSendTarget(fader, send.Target);
    }

    /// <summary>The track id of the return on <paramref name="bus"/>, or −1.</summary>
    public static int ReturnOnBus(TrackCollection tracks, int bus)
    {
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Return && tracks.GetReturnIndex(ti.Id) == bus) return ti.Id;
        return -1;
    }
}

/// <summary>One send held by one control.</summary>
internal sealed class SendGesture(TrackCollection tracks, Mixer? mixer, Track track, int bus)
{
    private MixGesture? _undo;

    public SendTarget Target { get; } = new(track.Id, SendControl.ReturnOnBus(tracks, bus));

    // Where the return is now; −1 once it or the track is gone.
    private int Bus => track.IsAvailable && Target.ReturnId >= 0 ? tracks.GetReturnIndex(Target.ReturnId) : -1;

    /// <summary>The send's level now; 0 when there is no such send any more.</summary>
    public float Level => Bus is >= 0 and var now ? track.GetSend(now) : 0;

    public void Begin()
    {
        if (_undo is not null || Bus is not (>= 0 and var now)) return;
        if (mixer is not null)
        {
            _undo = new MixGesture(mixer, MixGestureTarget.Send(Target.TrackId, now));
            _undo.Begin();   // before the write, so the envelope and the level are one step
        }
        track.Automation.BeginWrite(AutomationTarget.Send, now, -1, "");
    }

    /// <summary>False when there is no such send any more.</summary>
    public bool Set(double value)
    {
        if (Bus is not (>= 0 and var now)) return false;
        if (mixer is null || _undo is { IsOpen: true }) track.SetSend(now, (float)value);
        else MixEdit.Step(mixer, () => track.SetSend(now, (float)value), MixGestureTarget.Send(Target.TrackId, now));
        return true;
    }

    public void End()
    {
        if (Bus is >= 0 and var now) track.Automation.EndWrite(AutomationTarget.Send, now, -1, "");
        _undo?.End();
        _undo = null;
    }
}
