// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Arrangement keyboard moves and drop-below-the-last-track (specs/039-arrangement-keyboard-moves):
// the nudge step stops at the song start (#302), ⌥↑/⌥↓ skip rows that can't take the clips,
// a Shift-click selects the header range (#249), and a track "like" a source copies its
// instrument and devices but nothing it played, ahead of the returns, in one undo step (#301).

using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class ArrangementMovesTests
{
    private const int Utility = 4;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        // Nudge: a full step, clamped at 0, nothing at 0.
        yield return (ArrangementMoves.NudgeDelta(4, 1, +1) == 1 && ArrangementMoves.NudgeDelta(4, 1, -1) == -1,
            "moves: ←/→ nudge by the grid step");
        yield return (ArrangementMoves.NudgeDelta(0.25, 1, -1) == -0.25, "moves: a nudge left stops at the song start");
        yield return (ArrangementMoves.NudgeDelta(0, 1, -1) == 0, "moves: nothing moves left of the song start");

        // Row shift: rows 0 (audio) 1 (instrument) 2 (audio) 3 (audio); audio only on audio.
        bool[] audio = { true, false, true, true };
        bool Accepts(int from, int to) => audio[from] == audio[to];
        yield return (ArrangementMoves.RowShift(new[] { 0 }, 4, +1, Accepts) == 2, "moves: ⌥↓ skips a track that can't take the clip");
        yield return (ArrangementMoves.RowShift(new[] { 2, 3 }, 4, +1, Accepts) == 0, "moves: ⌥↓ at the last track does nothing");
        // Rows 0 1 audio, 2 instrument, 3 4 audio: a block on 3+4 can't stop half on row 2.
        bool[] five = { true, true, false, true, true };
        yield return (ArrangementMoves.RowShift(new[] { 3, 4 }, 5, -1, (f, t) => five[f] == five[t]) == -3,
            "moves: a two-row block moves until every clip lands on a track that takes it");
        yield return (ArrangementMoves.RowShift(new[] { 2, 3 }, 4, -1, Accepts) == 0,
            "moves: no shift when the block can't fit on matching tracks");

        // Header range: either direction, unknown anchor → just the target.
        int[] order = { 10, 11, 12, 13 };
        yield return (ArrangementMoves.Range(order, 13, 11).SequenceEqual(new[] { 11, 12, 13 }), "moves: Shift-click selects up to the anchor");
        yield return (ArrangementMoves.Range(order, 99, 12).SequenceEqual(new[] { 12 }), "moves: no anchor selects just the clicked track");
        yield return (ArrangementMoves.Range(order, 10, 99).Count == 0, "moves: a hidden target selects nothing");

        // Re-indexing after a block move: a nudge of clip 1 over all of clip 0 carves clip 0
        // away, so clip 1 becomes clip 0 and clip 2 becomes clip 1 (Greptile on #324: an open
        // editor kept the old index and its next edit went into another clip).
        using (var re = new Nota.Engine.Engine())
        {
            var t = re.Tracks.AddInstrument();
            t.Clips.AddMidi(4.0, 1.0);
            t.Clips.AddMidi(5.0, 2.0);
            t.Clips.AddMidi(12.0, 2.0);
            IReadOnlyList<double> Starts()
            {
                var l = new List<double>();
                while (t.Clips.TryGetSnapshot(l.Count, out var ci)) l.Add(ci.StartBeat);
                return l;
            }
            var before = new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() };
            bool ok = re.Tracks.MoveClipBlock(new[] { new ClipPlacementMove(t.Id, 1, t.Id, 4.0) });
            var map = ArrangementMoves.Reindex(before, new[] { (t.Id, 1) },
                re.Tracks.GetLastPlacedClips().Select(c => (c.TrackId, c.Index)).ToArray(),
                new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() });
            yield return (ok && map[(t.Id, 1)] == (t.Id, 0) && map[(t.Id, 0)] is null && map[(t.Id, 2)] == (t.Id, 1),
                $"moves: after a move that carves a clip away, clips are found at their new indices ({string.Join(", ", map.Select(kv => $"{kv.Key.Clip}→{kv.Value?.Clip.ToString() ?? "gone"}"))})");
            // Undo brings the carved clip back: an editor on the moved clip (now 0) goes back to
            // 1, and one on the clip behind it (now 1) back to 2 (Greptile on #324, round 2).
            var after = new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() };
            var inverse = ArrangementMoves.Invert(map, after);
            bool undone = re.History.Undo();
            var restored = new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() };
            yield return (undone && ArrangementMoves.SameStarts(restored, before) && !ArrangementMoves.SameStarts(restored, after)
                          && inverse[(t.Id, 0)] == (t.Id, 1) && inverse[(t.Id, 1)] == (t.Id, 2),
                "moves: undoing the move is recognised, and sends the clips back to their old indices");
            yield return (re.History.Redo() && ArrangementMoves.SameStarts(new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() }, after),
                "moves: redoing it is recognised too");
        }
        var cross = ArrangementMoves.Reindex(
            new Dictionary<int, IReadOnlyList<double>> { [1] = new[] { 0.0, 8.0 }, [2] = new[] { 0.0 } },
            new[] { (1, 0) }, new[] { (2, 1) },
            new Dictionary<int, IReadOnlyList<double>> { [1] = new[] { 8.0 }, [2] = new[] { 0.0, 4.0 } });
        yield return (cross[(1, 0)] == (2, 1) && cross[(1, 1)] == (1, 0) && cross[(2, 0)] == (2, 0),
            "moves: a clip moved to another track is where it landed, and the ones left behind close up");

        // #647: deleting a clip shifts the later ones down; an editor on the deleted one closes
        // and one on a later clip follows it, through undo and redo too.
        {
            using var de = new Nota.Engine.Engine();
            var t = de.Tracks.AddInstrument();
            foreach (double at in new[] { 0.0, 4.0, 8.0, 12.0 }) t.Clips.AddMidi(at, 4.0);
            IReadOnlyList<double> Starts()
            {
                var s = new List<double>();
                while (t.Clips.TryGetSnapshot(s.Count, out var ci)) s.Add(ci.StartBeat);
                return s;
            }
            var before = new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() };
            bool ok = t.Clips.Remove(1);
            var after = new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() };
            var map = ArrangementMoves.AfterRemoval(before, after);
            yield return (ok && map[(t.Id, 0)] == (t.Id, 0) && map[(t.Id, 1)] is null && map[(t.Id, 2)] == (t.Id, 1) && map[(t.Id, 3)] == (t.Id, 2),
                $"moves: after a clip delete, the deleted clip is gone and the later ones follow ({string.Join(", ", map.Select(kv => $"{kv.Key.Clip}→{kv.Value?.Clip.ToString() ?? "gone"}"))})");
            var inverse = ArrangementMoves.Invert(map, after);
            bool undone = de.History.Undo();
            yield return (undone && ArrangementMoves.SameStarts(new Dictionary<int, IReadOnlyList<double>> { [t.Id] = Starts() }, before)
                          && inverse[(t.Id, 1)] == (t.Id, 2) && inverse[(t.Id, 2)] == (t.Id, 3),
                "moves: undoing the delete is recognised, and the later clips go back to their indices");
        }

        // A range cut that removes clip 0 whole and carves clip 1's tail into two: clip 2 keeps
        // its place by its start, the carved right piece is passed over, a cut head is gone.
        {
            var before = new Dictionary<int, IReadOnlyList<double>> { [1] = new[] { 0.0, 4.0, 8.0, 12.0 } };
            var after = new Dictionary<int, IReadOnlyList<double>> { [1] = new[] { 4.0, 6.5, 8.0, 12.0 } };
            var map = ArrangementMoves.AfterRemoval(before, after);
            yield return (map[(1, 0)] is null && map[(1, 1)] == (1, 0) && map[(1, 2)] == (1, 2) && map[(1, 3)] == (1, 3),
                $"moves: after a range cut, clips are found past the pieces it carved ({string.Join(", ", map.Select(kv => $"{kv.Key.Clip}→{kv.Value?.Clip.ToString() ?? "gone"}"))})");
        }

        // A track like the source.
        using var eng = new Nota.Engine.Engine();
        var inst = eng.Tracks.AddInstrument();
        inst.Devices.AddAudioEffectIndex(Utility);
        inst.SetVolume(0.5f);
        int clip = inst.Clips.AddMidi(4.0, 4.0);
        inst.Automation.Add(Nota.Engine.AutomationTarget.Pan, -1, -1);
        var ret = eng.Tracks.AddReturn()!;
        int kind = inst.Devices.InstrumentKind;

        var like = eng.Tracks.AddLike(inst)!;
        int idx = IndexOf(eng, like.Id);
        yield return (idx == IndexOf(eng, ret.Id) - 1, $"moves: the new track lands before the returns (row {idx})");
        eng.Tracks.TryGetSnapshot(idx, out var info);
        yield return (info.Kind == TrackKind.Instrument && like.Devices.InstrumentKind == kind && like.Devices.AudioEffectCount == inst.Devices.AudioEffectCount,
            "moves: it has the source's instrument and devices");
        yield return (info.ClipCount == 0 && like.Automation.Count == 0 && info.GroupId == -1,
            "moves: it has no clips, automation or group");
        yield return (Math.Abs(info.Volume - 0.5f) < 1e-4, "moves: it keeps the source's mix");

        // Track + clip move undo together.
        int track0 = eng.Tracks.Count;
        eng.History.BeginGroup();
        var like2 = eng.Tracks.AddLike(inst)!;
        bool moved = eng.Tracks.MoveClipBlock(new[] { new ClipPlacementMove(inst.Id, clip, like2.Id, 8.0) });
        eng.History.EndGroup();
        like2.Clips.TryGetSnapshot(0, out var ci);
        yield return (moved && Math.Abs(ci.StartBeat - 8.0) < 1e-9, "moves: a clip moves onto the new track at its drop beat");
        yield return (eng.History.Undo() && eng.Tracks.Count == track0 && inst.Clips.TryGetSnapshot(clip, out var back) && Math.Abs(back.StartBeat - 4.0) < 1e-9,
            "moves: one undo takes back the move and the new track");

        // A track added after the returns exist sits after them in the graph; the new track
        // still goes below the last regular track, not above it (Mac check of #324).
        var late = eng.Tracks.AddInstrument();
        var like3 = eng.Tracks.AddLike(inst)!;
        yield return (IndexOf(eng, like3.Id) == IndexOf(eng, late.Id) + 1,
            $"moves: the new track lands below the last track added (row {IndexOf(eng, like3.Id)}, last track row {IndexOf(eng, late.Id)})");

        // Only regular tracks have a "like".
        var grp = eng.Tracks.Group(new[] { inst.Id })!;
        yield return (eng.Tracks.AddLike(ret) is null && eng.Tracks.AddLike(grp) is null,
            "moves: no new track like a return or a group");
        var child = eng.Tracks.AddLike(inst)!;
        eng.Tracks.TryGetSnapshot(IndexOf(eng, child.Id), out var ci2);
        yield return (ci2.GroupId == -1, "moves: a track like a group member is top-level");
    }

    private static int IndexOf(Nota.Engine.Engine eng, int id)
    {
        for (int i = 0; i < eng.Tracks.Count; i++)
            if (eng.Tracks.TryGetSnapshot(i, out var t) && t.Id == id) return i;
        return -1;
    }
}
