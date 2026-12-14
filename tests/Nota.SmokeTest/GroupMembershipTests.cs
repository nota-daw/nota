// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Taking one track out of its group (#488, #489): the track leaves, the group keeps its other
// members and its devices, the track lands right after the group, and it is one undo step —
// also when every track in the project is grouped. Dissolving a whole group can be undone with
// its devices.

using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class GroupMembershipTests
{
    private const int Utility = 4;

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        int a = e.Tracks.AddAudio().Id, b = e.Tracks.AddAudio().Id, c = e.Tracks.AddAudio().Id;
        int g = e.Tracks.Group([a, b, c])!.Id;   // every track is grouped
        var devices = e.Tracks.FindById(g)!.Devices;
        devices.AddAudioEffectIndex(Utility);
        int fx = devices.AudioEffectCount;

        yield return (!TrackGroups.LeaveGroup(e.Tracks, e.History, g), "groups: a top-level group has no group to leave");
        yield return (TrackGroups.LeaveGroup(e.Tracks, e.History, a), "groups: a member leaves its group even when every track is grouped");
        yield return (Info(e.Tracks, a).GroupId == -1 && Info(e.Tracks, b).GroupId == g && Info(e.Tracks, c).GroupId == g,
            "groups: only that track leaves; the others stay members");
        yield return (Info(e.Tracks, g).Kind == TrackKind.Group && devices.AudioEffectCount == fx, "groups: the group and its devices stay");
        yield return (Order(e.Tracks).SequenceEqual(new[] { g, b, c, a }), "groups: the track lands right after the group");
        yield return (e.History.Undo() && Info(e.Tracks, a).GroupId == g && Order(e.Tracks).SequenceEqual(new[] { g, a, b, c }),
            "groups: leaving is one undo step");

        // Nested: a track leaves an inner group into the outer one, not to the top level.
        int inner = e.Tracks.Group([b, c])!.Id;
        yield return (Info(e.Tracks, inner).GroupId == g, "groups: (an inner group nests in the outer one)");
        yield return (TrackGroups.LeaveGroup(e.Tracks, e.History, b) && Info(e.Tracks, b).GroupId == g && Info(e.Tracks, c).GroupId == inner,
            "groups: leaving an inner group moves the track up one level");

        // Dissolving the whole group drops the group track; undo brings it back with its devices.
        e.Tracks.TryUngroup(e.Tracks.FindById(g)!);
        yield return (!Order(e.Tracks).Contains(g), "groups: Ungroup dissolves the group");
        yield return (e.History.Undo() && Order(e.Tracks).Contains(g) && devices.AudioEffectCount == fx && Info(e.Tracks, inner).GroupId == g,
            "groups: undoing an Ungroup brings the group back with its devices");

        // Members need not be adjacent: grouping p and q around an ungrouped x leaves engine
        // order [h, p, x, q]. p must land right after the group's rows, before x.
        using var e2 = new Nota.Engine.Engine();
        int p = e2.Tracks.AddAudio().Id, x = e2.Tracks.AddAudio().Id, q = e2.Tracks.AddAudio().Id;
        int h = e2.Tracks.Group([p, q])!.Id;
        yield return (Order(e2.Tracks).SequenceEqual(new[] { h, p, x, q }), "groups: (members around an ungrouped track)");
        yield return (TrackGroups.LeaveGroup(e2.Tracks, e2.History, p) && Info(e2.Tracks, p).GroupId == -1
            && Order(e2.Tracks).IndexOf(p) > Order(e2.Tracks).IndexOf(h) && Order(e2.Tracks).IndexOf(p) < Order(e2.Tracks).IndexOf(x),
            "groups: with non-adjacent members the track still lands right after the group, before the next track");
    }

    private static TrackSnapshot Info(TrackCollection tracks, int id) =>
        tracks.FindById(id) is { } track && track.TryGetSnapshot(out var info) ? info : default;

    private static List<int> Order(TrackCollection tracks)
    {
        var l = new List<int>();
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var ti) && ti.Kind != TrackKind.Return) l.Add(ti.Id);
        return l;
    }
}
