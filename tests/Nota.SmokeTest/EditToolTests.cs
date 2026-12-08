// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip editor's edit tools (specs/125): which tools each editor offers, the primary /
// secondary tool state, option clamping, the notes a drag touches (HitSet) and the chord
// stamp. Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --edittools`.

using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;

namespace Nota.SmokeTest;

internal static class EditToolTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        // ---- EditTool / ToolState -----------------------------------------------------
        var midi = EditTools.OfferedBy(ToolEditor.Midi);
        yield return (midi.Count > 0 && midi[0] == EditTool.Select && midi.Contains(EditTool.Draw) && midi.Contains(EditTool.Erase),
            "tools: the MIDI palette starts with Select and has Draw and Erase");
        yield return (EditTools.Number(EditTool.Select) == 1 && EditTools.Number(EditTool.Draw) == 2 && EditTools.Number(EditTool.Erase) == 5
                      && EditTools.Number(EditTool.Mute) == 7, "tools: keys 1–7 follow the palette order");
        yield return (EditTools.ActionId(EditTool.Draw) == "clip.tool.draw" && EditTools.ActionId(EditTool.Erase, true) == "clip.tool.secondary.erase",
            "tools: action ids name the tool");
        yield return (!EditTools.Offers(ToolEditor.Audio, EditTool.Mute) && !EditTools.Offers(ToolEditor.Audio, EditTool.Paint),
            "tools: audio offers no Paint or Mute");

        var s = new ToolState();
        yield return (s.Primary == EditTool.Select && s.Secondary == EditTool.Draw && !s.SecondaryHeld,
            "tools: Select is primary and Draw secondary by default");
        yield return (s.ActiveFor(ToolEditor.Midi) == EditTool.Select, "tools: without the hold the primary is active");
        s.Hold(true);
        yield return (s.ActiveFor(ToolEditor.Midi) == EditTool.Draw, "tools: holding the key makes the secondary active");
        s.Hold(false);
        yield return (s.ActiveFor(ToolEditor.Midi) == EditTool.Select, "tools: releasing it goes back to the primary");
        int changes = 0;
        s.Changed += () => changes++;
        s.SetPrimary(EditTool.Erase);
        s.SetPrimary(EditTool.Erase);
        yield return (changes == 1 && s.ActiveFor(ToolEditor.Midi) == EditTool.Erase, "tools: picking the same tool twice raises one change");
        s.SetSecondary(EditTool.Erase);
        s.Hold(true);
        yield return (s.ActiveFor(ToolEditor.Midi) == EditTool.Erase, "tools: the same tool as primary and secondary is fine");
        s.Hold(false);
        s.SetPrimary(EditTool.Mute);
        yield return (EditTools.Offers(ToolEditor.Midi, EditTool.Mute) ? s.ActiveFor(ToolEditor.Audio) == EditTool.Select : s.ActiveFor(ToolEditor.Midi) == EditTool.Select,
            "tools: a primary the editor does not offer leaves it on Select");
        yield return (s.Primary == EditTool.Mute, "tools: the pick stays for the other editor");
        s.SetPrimary(EditTool.Draw);
        s.SetSecondary(EditTool.Mute);
        s.Hold(true);
        yield return (s.ActiveFor(ToolEditor.Audio) == EditTool.Draw, "tools: a held secondary the editor does not offer falls back to the primary");

        // ---- Options ---------------------------------------------------------------------
        var d = new DrawOptions { Velocity = 300, Chord = "nonsense", Length = GridStep.Of(42, true) }.Valid();
        yield return (d.Velocity == 127 && d.Chord == Chords.Off && d.Length is { Index: GridStep.Count - 1, Triplet: false },
            "options: velocity clamps, an unknown chord reads as Off, a step snaps onto the ladder");
        yield return (new DrawOptions { Velocity = 0 }.Valid().Velocity == 1, "options: velocity is at least 1");
        yield return (new DrawOptions().Length is null && new DrawOptions().Velocity == 100, "options: Draw defaults to the last used length at velocity 100");
        yield return (new EraseOptions().Notes && !new EraseOptions().Lanes && new EraseOptions { Target = EraseTarget.Both }.Lanes,
            "options: Erase targets notes by default; Both takes lanes too");

        // ---- HitSet ----------------------------------------------------------------------
        // Three notes on rows 0, 1, 2 (C … D), one beat each at beats 0, 1, 2, and one of another clip on row 1 at beat 3.
        var boxes = new[] { new HitSet.Box(0, 1, 0), new HitSet.Box(1, 1, 1), new HitSet.Box(2, 1, 2), new HitSet.Box(3, 1, 1) };
        var straight = HitSet.Touched(new[] { (0.1, 1.5), (3.9, 1.5) }, boxes);
        yield return (straight.SetEquals(new[] { 1, 3 }), "hits: a straight swipe along a row touches the notes on it");
        var diagonal = HitSet.Touched(new[] { (0.2, 0.2), (2.8, 2.8) }, boxes);
        yield return (diagonal.SetEquals(new[] { 0, 1, 2 }), "hits: a diagonal swipe touches every note it crosses");
        var back = HitSet.Touched(new[] { (3.5, 1.5), (1.5, 1.5), (3.6, 1.5) }, boxes);
        yield return (back.SetEquals(new[] { 1, 3 }), "hits: backtracking counts each note once");
        var owned = HitSet.Touched(new[] { (0.1, 1.5), (3.9, 1.5) }, boxes, i => i != 3);
        yield return (owned.SetEquals(new[] { 1 }), "hits: notes of another clip are ignored");
        var click = HitSet.Touched(new[] { (2.5, 2.5) }, boxes);
        yield return (click.SetEquals(new[] { 2 }), "hits: a click touches the note under it");
        var gap = HitSet.Touched(new[] { (0.5, 3.5), (2.5, 3.5) }, boxes);
        yield return (gap.Count == 0, "hits: a swipe over empty rows touches nothing");
        var fast = new HashSet<int>();
        bool added = HitSet.AddSegment(fast, (0, 0.5), (4, 0.5), boxes);
        yield return (added && fast.SetEquals(new[] { 0 }) && !HitSet.AddSegment(fast, (0, 0.5), (4, 0.5), boxes),
            "hits: a long segment between two samples misses nothing and adds nothing twice");

        // ---- Chords ------------------------------------------------------------------------
        yield return (Chords.Pitches(Chords.Off, 60).SequenceEqual(new[] { 60 }), "chords: Off places one note");
        yield return (Chords.Pitches("minor", 60).SequenceEqual(new[] { 60, 63, 67 }) && Chords.Pitches("major7", 60).SequenceEqual(new[] { 60, 64, 67, 71 }),
            "chords: minor and major 7 build up from the clicked pitch");
        yield return (Chords.Pitches("major", 125).SequenceEqual(new[] { 125 }), "chords: tones past 127 are dropped");
        yield return (Chords.All.Count == 10 && Chords.All.All(c => c.Offsets[0] == 0), "chords: ten chords, each starting on the clicked pitch");

        // ---- SegmentBend (US9) ------------------------------------------------------------
        // A lane 100 px per beat and 100 px tall, value 0 at the bottom and 1 at the top.
        static double BX(double beat) => beat * 100;
        static double XB(double x) => x / 100;
        static double VY(double v) => 100 - v * 100;
        var rise = new[] { new BendPoint(0, 0, 0f), new BendPoint(1, 1, 0f), new BendPoint(2, 1, 0f) };
        yield return (SegmentBend.Hit(rise, 50, 50, BX, XB, VY) == 0 && SegmentBend.Hit(rise, 150, 0, BX, XB, VY) == 1,
            "bend: the pointer on a segment's line finds its left point");
        yield return (SegmentBend.Hit(rise, 2, 98, BX, XB, VY) == -1 && SegmentBend.Hit(rise, 50, 20, BX, XB, VY) == -1,
            "bend: near a point, or away from the line, there is no segment");
        yield return (SegmentBend.Bend(0.5, 0.5, 0.9) == 0f, "bend: a flat segment stays straight");
        float up = SegmentBend.Bend(0, 1, 0.8);
        yield return (up > 0 && Math.Abs(AutomationCurve.Lerp(0, 1, 0.5, up) - 0.8) < 1e-3,
            "bend: above the midpoint of a rising segment bends it up, through the pointer (as the audio envelope)");
        yield return (SegmentBend.Bend(0, 1, 5) == SegmentBend.Bend(0, 1, 0.99) && SegmentBend.Bend(0, 1, -5) == SegmentBend.Bend(0, 1, 0.01),
            "bend: the midpoint is held inside the segment");
        var bent = new[] { new BendPoint(0, 0, up), new BendPoint(1, 1, 0f) };
        var moved = new[] { bent[0], bent[1] with { Beat = 1.5, Value = 0.7 } };
        yield return (moved[0].Curve == up && SegmentBend.Hit(moved, BX(0.75), VY(AutomationCurve.Lerp(0, 0.7, 0.5, up)), BX, XB, VY) == 0,
            "bend: moving an end point keeps the curve");
    }
}
