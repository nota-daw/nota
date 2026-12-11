// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Exclusive record-arm (#332): arming a track with a plain click arms that track alone, so
// picking which instrument the keyboard plays is one click; the additive form (⌘-click, or
// Ctrl-click on Windows / Linux) arms or disarms one track and leaves the others as they are.
// With arm-on-select on (Transport ▸ Auto-arm selected track, off by default), selecting an
// instrument track arms it the same way, while the arms are still the one the selection picked.
// A linked group (specs/076) arms as one track: arming or disarming a member does the same to
// every member of its link set, unless the click bypasses the link (⌥-click).

using System.Collections.Generic;
using Nota.Engine;
using Nota.Application.Editing;

namespace Nota.Presentation;

public static class TrackArm
{
    /// <summary>Arms or disarms <paramref name="trackId"/> — and, when <paramref name="linked"/>,
    /// the other members of its link set. Arming without <paramref name="additive"/> disarms every
    /// track outside the set first — except while recording, where disarming would end another
    /// track's take. Returns true when tracks other than <paramref name="trackId"/> changed.</summary>
    public static bool Set(Nota.Engine.Engine engine, int trackId, bool on, bool additive, bool linked = true)
    {
        var tracks = engine.Tracks;
        if (tracks.FindById(trackId) is not { } target) return false;
        var set = new HashSet<int> { trackId };
        if (linked) foreach (var m in Links(engine).Members(trackId)) set.Add(m);
        bool others = false;
        int count = tracks.Count;
        for (int i = 0; i < count; i++)
        {
            if (!tracks.TryGetSnapshot(i, out var t) || t.Id == trackId) continue;
            bool next = set.Contains(t.Id) ? on : t.IsArmed && (!on || additive || engine.Recorder.IsRecording);
            if (t.IsArmed == next || tracks.At(i) is not { } track) continue;
            track.SetArmed(next);
            others = true;
        }
        target.SetArmed(on);
        return others;
    }

    /// <summary>Arm-on-select: selecting an instrument track arms it alone, so the keyboard
    /// plays the track you're on. The arms are left as they are while recording, when the
    /// track is already armed, and when they're a set built by hand — several tracks, or an
    /// audio track. A linked set counts as one track. Returns true when any arm changed.</summary>
    public static bool FollowSelection(Nota.Engine.Engine engine, int trackId)
    {
        if (engine.Recorder.IsRecording) return false;
        var links = Links(engine);
        var own = new HashSet<int>(links.Members(trackId)) { trackId };
        bool isInstrument = false;
        var armedOthers = new HashSet<int>();   // link roots (or track ids) of armed tracks outside the set
        int count = engine.Tracks.Count;
        for (int i = 0; i < count; i++)
        {
            if (!engine.Tracks.TryGetSnapshot(i, out var t)) continue;
            bool inst = t.Kind == TrackKind.Instrument;
            if (t.Id == trackId)
            {
                if (t.IsArmed) return false;
                isInstrument = inst;
            }
            else if (own.Contains(t.Id)) continue;
            else if (t.IsArmed)
            {
                if (!inst) return false;
                int root = links.RootOf(t.Id);
                armedOthers.Add(root >= 0 ? -root : t.Id);   // a linked set is one track
            }
        }
        if (!isInstrument || armedOthers.Count > 1) return false;
        Set(engine, trackId, true, additive: false);
        return true;
    }

    /// <summary>The link sets as the engine has them now.</summary>
    public static GroupLink Links(Nota.Engine.Engine engine)
    {
        var tracks = engine.Tracks;
        int count = tracks.Count;
        var nodes = new List<LinkTrack>(count);
        bool anyGroup = false;
        for (int i = 0; i < count; i++)
        {
            if (!tracks.TryGetSnapshot(i, out var t)) continue;
            bool group = t.Kind == TrackKind.Group;
            anyGroup |= group;
            bool linked = group && tracks.At(i)?.IsEditLinked == true;
            nodes.Add(new LinkTrack(t.Id, t.GroupId, group, t.Kind == TrackKind.Return, linked));
        }
        return anyGroup ? GroupLink.Build(nodes) : GroupLink.None;
    }
}
