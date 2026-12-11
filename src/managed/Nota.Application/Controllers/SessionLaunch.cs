// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A Session slot or scene launch button pressed from outside the grid (#601: a pad or a button
// mapped with MIDI Learn). It does what a click on that button does, through the engine alone, so
// a mapping works whether or not the Session view is showing:
//   a clip          launches — with the pad's velocity, scaled by the clip's velocity amount —
//                   and its release stops a Gate / Repeat clip, as letting go of the button does;
//   a take          recording (or waiting for its boundary) in the slot stops recording;
//   an empty slot   records on an armed track, else stops the track when the slot has its stop
//                   button, else does nothing;
//   a scene         launches its row.
// A slot or scene past the last row does nothing: the engine would read a direct launch of a row
// that doesn't exist as "stop the track".

using Nota.Engine;

namespace Nota.Application.Controllers;

public static class SessionLaunch
{
    /// <summary>The slot's launch button went down, with <paramref name="velocity"/> 0..1.</summary>
    public static void Press(Nota.Engine.Engine engine, int trackId, int scene, float velocity = 1f)
    {
        var session = engine.Session;
        if (!HasRow(session, scene) || FindTrack(engine, trackId) is not { } track || !track.TryGetSnapshot(out var info)) return;
        var state = session.GetSlotState(track, scene);
        if (state is SlotState.Recording or SlotState.RecordPending ||
            session.TryGetRecordTarget(out int target, out int row, out _) && target == trackId && row == scene)
        {
            session.StopRecordingSlot(track);
            return;
        }

        if (state != SlotState.Empty) session.LaunchSlot(track, scene, Math.Clamp(velocity, 0f, 1f));
        else if (info.IsArmed) engine.Recorder.RecordSlot(track, scene);
        else if (session.GetSlotStopButton(track, scene)) session.StopSlot(track);
    }

    /// <summary>Release the slot's launch button. The engine stops Gate and Repeat clips.</summary>
    public static void Release(Nota.Engine.Engine engine, int trackId, int scene)
    {
        if (HasRow(engine.Session, scene) && FindTrack(engine, trackId) is { } track)
            engine.Session.ReleaseSlot(track, scene);
    }

    /// <summary>Launch a scene, honoring each empty slot's stop button.</summary>
    public static void Scene(Nota.Engine.Engine engine, int scene)
    {
        if (HasRow(engine.Session, scene)) engine.Session.LaunchScene(scene);
    }

    private static bool HasRow(Session session, int scene) => scene >= 0 && scene < session.SceneCount;

    private static Track? FindTrack(Nota.Engine.Engine engine, int trackId) => trackId > 0 ? engine.Tracks.FindById(trackId) : null;
}
