// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Clip editor math (specs/036-clip-editor-batch): the audio editor's content ↔ arrangement map
// (playhead, ruler seeks and labels), the shared ruler labels, a clip's warp tempo and the live
// warp-drag remap. Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --clipeditor`.

using System.Globalization;
using Nota.App;

namespace Nota.SmokeTest;

internal static class ClipEditorTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static bool Near(double a, double b, double eps = 1e-9) => Math.Abs(a - b) <= eps;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        // ---- ClipTimeMap ------------------------------------------------------------
        // Warped clip at beat 32, 8 beats long, full warp 8 beats, untrimmed.
        var warped = new ClipTimeMap(32, 8, ClipContentDomain.WarpBeats, 8, 0, 8, false, false);
        yield return (Near(warped.ArrangementBeatAtContent(0), 32), "map: warped clip start reads its arrangement beat");
        yield return (Near(warped.ArrangementBeatAtContent(0.5), 36), "map: warped clip middle");
        // Start bracket trimmed one bar in (4 of 12 warp beats); the clip plays 8 beats from 32.
        var trimmed = new ClipTimeMap(32, 8, ClipContentDomain.WarpBeats, 12, 4, 12, false, false);
        yield return (Near(trimmed.ArrangementBeatAtContent(4.0 / 12), 32), "map: trimmed Start bracket reads the clip start");
        yield return (Near(trimmed.ArrangementBeatAtContent(0), 28), "map: audio before the Start bracket reads before the clip");
        yield return (trimmed.PlayFracAtContent(0) < 0, "map: left of the played window is not clamped");
        // Reversed: the content's end plays first.
        var rev = new ClipTimeMap(0, 4, ClipContentDomain.WarpBeats, 4, 0, 4, true, false);
        yield return (Near(rev.ArrangementBeatAtContent(1), 0) && Near(rev.ArrangementBeatAtContent(0), 4), "map: reversed clip plays its end first");
        // Unwarped: 96 000 frames, region 24 000..72 000, plays 4 beats at 16.
        var unwarped = new ClipTimeMap(16, 4, ClipContentDomain.SourceFrames, 96000, 24000, 72000, false, false);
        yield return (Near(unwarped.ArrangementBeatAtContent(0.25), 16) && Near(unwarped.ArrangementBeatAtContent(0.75), 20), "map: unwarped region maps onto the clip");
        bool roundTrip = true;
        foreach (var m in new[] { warped, trimmed, rev, unwarped })
            for (double c = 0; c <= 1.0001; c += 0.125)
            {
                roundTrip &= Near(m.ContentAtPlayFrac(m.PlayFracAtContent(c)), c, 1e-9);
                roundTrip &= Near(m.ContentAtArrangementBeat(m.ArrangementBeatAtContent(c)), c, 1e-9);
            }
        yield return (roundTrip, "map: content ↔ played frac ↔ arrangement beat round-trips");
        var empty = new ClipTimeMap(0, 4, ClipContentDomain.WarpBeats, 0, 0, 0, false, false);
        yield return (empty.PlayFracAtContent(0.5) == 0 && !double.IsNaN(empty.ContentAtPlayFrac(0.5)), "map: an empty clip stays NaN-free");

        // ---- RulerLabels --------------------------------------------------------------
        yield return (RulerLabels.Bars(32, 4, 4, Inv) == "9", "labels: bar 9");
        yield return (RulerLabels.Bars(33, 1, 4, Inv) == "9.2", "labels: beat 9.2");
        yield return (RulerLabels.Bars(33.5, 0.25, 4, Inv) == "9.2.3", "labels: 16th 9.2.3");
        yield return (RulerLabels.Bars(33.5, 1, 4, Inv) == "9.2", "labels: a beat step shows no 16ths");
        yield return (RulerLabels.Bars(-2, 1, 4, Inv) == "1", "labels: negative positions clamp to 1");
        yield return (RulerLabels.Time(16, 1, Inv) == "0:16", "labels: time m:ss");
        yield return (RulerLabels.Time(75.5, 0.5, Inv) == "1:15.5", "labels: time tenths");
        yield return (RulerLabels.Time(1.25, 0.01, Inv) == "0:01.25", "labels: time hundredths");
        yield return (RulerLabels.Time(0.0625, 0.001, Inv) == "0:00.063", "labels: time milliseconds");
        yield return (RulerLabels.ParseTime("1:02.5") == 62.5 && RulerLabels.ParseTime(" 62,5 ") == 62.5 && RulerLabels.ParseTime("0:04") == 4, "labels: a typed time reads back");
        yield return (new[] { "", "a", "1:60", "1:2:3", "-1", ":" }.All(t => RulerLabels.ParseTime(t) is null), "labels: what is no time is refused");
        // A clip at beat 32 whose beats last twice as long in the song.
        var ruler = new EnvelopeRuler(32, 2, 120, 4);
        bool inTime = RulerDisplay.ShowTime;
        RulerDisplay.Set(false);
        yield return (ruler.Write(1.5, Inv) == "9.4.1" && ruler.Read("9.4.1") == 1.5 && ruler.Read("9") == 0 && ruler.Read("8") == -2 && ruler.ReadLength("0.1") == 0.5, "envelope ruler: bars read back as clip beats");
        RulerDisplay.Set(true);
        yield return (ruler.Write(1.5, Inv) == "0:17.500" && ruler.Read("0:17.5") == 1.5 && ruler.ReadLength("1") == 1 && ruler.Read("9.4.1") is null, "envelope ruler: so does time");
        RulerDisplay.Set(inTime);
        yield return (RulerLabels.Time(59.9996, 0.001, Inv) == "1:00.000", "labels: rounding carries into the minute");
        yield return (Near(RulerLabels.Seconds(32, 120), 16) && Near(RulerLabels.BeatsAt(16, 120), 32), "labels: beats ↔ seconds at the tempo");

        // ---- ClipTempo ----------------------------------------------------------------
        const double sr = 48000;
        // One segment: 2 bars (8 beats) over 4 s of audio = 120 BPM; same formula as the segment chip.
        double[] src1 = { 0, 192000 }, beat1 = { 0, 8 };
        double chip = (beat1[1] - beat1[0]) * sr * 60.0 / (src1[1] - src1[0]);
        double t1 = ClipTempo.Bpm(src1, beat1, 0, 0, sr);
        yield return (Near(t1, 120, 1e-9) && Near(t1, chip, 1e-9), "tempo: one segment equals its chip");
        // Three segments at different tempos; scaling keeps their ratios.
        double[] src3 = { 0, 48000, 120000, 192000 }, beat3 = { 0, 2, 5, 8 };
        double t3 = ClipTempo.Bpm(src3, beat3, 0, 0, sr);
        var (sb, ps, pe) = ClipTempo.Scale(beat3, 0, 0, t3, t3 * 2);
        bool ratios = true;
        for (int i = 1; i < beat3.Length; i++) ratios &= Near(sb[i] / beat3[i], 2, 1e-12);
        yield return (ratios && ps == 0 && pe == 0, "tempo: scaling keeps segment ratios; play end 0 stays 0");
        yield return (Near(ClipTempo.Bpm(src3, sb, 0, 0, sr), t3 * 2, 1e-9), "tempo: the scaled clip reads the new tempo");
        // Trimmed window: only the played part counts, and the window scales with the beats.
        double tTrim = ClipTempo.Bpm(src3, beat3, 2, 5, sr);
        double seg2 = 3 * sr * 60.0 / 72000;
        yield return (Near(tTrim, seg2, 1e-9), "tempo: a trimmed window reads its own tempo");
        var (_, ps2, pe2) = ClipTempo.Scale(beat3, 2, 5, tTrim, tTrim / 2);
        yield return (Near(ps2, 1) && Near(pe2, 2.5), "tempo: the trim window scales");
        yield return (ClipTempo.Half(30) == null && ClipTempo.Double(600) == null, "tempo: ÷2 / ×2 stay in 20–999 BPM");
        yield return (ClipTempo.Half(87) == 43.5 && ClipTempo.Double(87) == 174, "tempo: ÷2 / ×2 in range");
        yield return (ClipTempo.Bpm(new double[] { 0 }, new double[] { 0 }, 0, 0, sr) == 0, "tempo: under two markers reads 0");

        // ---- WarpRemap ----------------------------------------------------------------
        double[] live = { 0, 2, 5, 8 };
        bool identity = true;
        for (double b = 0; b <= 8; b += 0.25) identity &= Near(WarpRemap.OldBeatAt(src3, beat3, live, b), b, 1e-9);
        yield return (identity, "remap: unchanged markers are the identity");
        double[] moved = { 0, 3, 5, 8 };   // the second marker dragged a beat later
        bool mono = true, ends = true;
        double prev = -1;
        for (double b = 0; b <= 8; b += 0.125) { double o = WarpRemap.OldBeatAt(src3, beat3, moved, b); mono &= o > prev; prev = o; }
        ends &= Near(WarpRemap.OldBeatAt(src3, beat3, moved, 0), 0) && Near(WarpRemap.OldBeatAt(src3, beat3, moved, 8), 8);
        yield return (mono, "remap: monotone over a dragged middle marker");
        yield return (ends, "remap: fixed end markers stay put");
        yield return (Near(WarpRemap.OldBeatAt(src3, beat3, moved, 3), 2, 1e-9), "remap: the dragged marker shows the audio it carries");
        bool inverse = true;
        for (double b = 0; b <= 8; b += 0.25) inverse &= Near(WarpRemap.NewBeatAt(src3, beat3, moved, WarpRemap.OldBeatAt(src3, beat3, moved, b)), b, 1e-9);
        yield return (inverse, "remap: NewBeatAt inverts OldBeatAt");
        double[] stretched = { 0, 2, 5, 10 };   // the last marker dragged out
        yield return (Near(WarpRemap.OldBeatAt(src3, beat3, stretched, 10), 8, 1e-9) && Near(WarpRemap.OldBeatAt(src3, beat3, stretched, 7.5), 6.5, 1e-9),
            "remap: dragging the last marker stretches the last segment");

        // ---- PanelSections (specs/125) ----------------------------------------------
        // The MIDI side panel: Clip, Notes, Scale, Display, Generate (index 4), 29px apart.
        double[] sec = { 120, 150, 110, 40, 330 };
        double[]?[] more = { new double[] { 26 }, new double[] { 40 }, null, null, new double[] { 60, 40, 30 } };
        const double moreRow = 24;
        const double gap = 29;
        double stacked = PanelSections.Stacked(sec, 4, gap);
        yield return (Near(stacked, 420 + 3 * gap), "sections: a stack holds every section but Generate, with the gaps between");
        var tallPanel = PanelSections.Choose(sec, 1, 4, 600, gap, more, moreRow);
        yield return (tallPanel.Mode == PanelSections.Mode.Stack && tallPanel.Picked == 1 && Near(tallPanel.Height, stacked),
            "sections: a tall panel stacks them and keeps the pick as the focused one");
        var middle = PanelSections.Choose(sec, 1, 4, 300, gap, more, moreRow);
        yield return (middle.Mode == PanelSections.Mode.Stack && middle.First == 1 && middle.Last == 2 && Near(middle.Height, 150 + gap + 110),
            "sections: a medium panel stacks the pick with the sections after it that fit");
        var lastPick = PanelSections.Choose(sec, 3, 4, 200, gap, more, moreRow);
        yield return (lastPick.Mode == PanelSections.Mode.Stack && lastPick.First == 2 && lastPick.Last == 3 && lastPick.Shows(2, 4) && !lastPick.Shows(1, 4),
            "sections: with nothing after the pick, the stack grows upward");
        var shortPanel = PanelSections.Choose(sec, 1, 4, 200, gap, more, moreRow);
        yield return (shortPanel.Mode == PanelSections.Mode.Single && Near(shortPanel.Height, 150) && shortPanel.Shows(1, 4) && !shortPanel.Shows(0, 4),
            "sections: a short panel shows only the picked section");
        double[] gapless = { 120, 0, 110, 40, 330 };   // Notes not available here
        var skip = PanelSections.Choose(gapless, 0, 4, 120 + gap + 110 + 1, gap, more, moreRow);
        yield return (skip.Mode == PanelSections.Mode.Stack && skip.Last >= 2 && Near(skip.Height, 120 + gap + 110),
            "sections: a section that is not available costs no room in the stack");
        var tiny = PanelSections.Choose(sec, 1, 4, 120, gap, more, moreRow);
        yield return (tiny.Mode == PanelSections.Mode.SingleWithOverflow && tiny.Hidden == 1 && Near(tiny.Height, 150 + moreRow - 40),
            "sections: a section taller than the panel moves its secondary rows to More");
        var oneRow = PanelSections.Choose(sec, 4, 4, 325, gap, more, moreRow);
        var twoRows = PanelSections.Choose(sec, 4, 4, 300, gap, more, moreRow);
        yield return (oneRow.Hidden == 1 && Near(oneRow.Height, 330 + moreRow - 30) && twoRows.Hidden == 2 && Near(twoRows.Height, 330 + moreRow - 70),
            "sections: rows go to More one at a time, the least important first, only as many as the height needs");
        var generate = PanelSections.Choose(sec, 4, 4, 2000, gap, more, moreRow);
        yield return (generate.Mode == PanelSections.Mode.Single && generate.Picked == 4 && !generate.Shows(3, 4),
            "sections: Generate always shows on its own, however tall the panel");
        yield return (!tallPanel.Shows(4, 4), "sections: a stack never takes in Generate");
        // Text size +2 pt grows every section about 18 %: the same panel height stacks fewer.
        double[] big = Array.ConvertAll(sec, h => h * 1.18);
        var normal = PanelSections.Choose(sec, 0, 4, 520, gap, more, moreRow);
        var larger = PanelSections.Choose(big, 0, 4, 520, gap, more, moreRow);
        yield return (normal.Last - normal.First == 3 && larger.Last - larger.First < 3,
            "sections: the threshold follows the measured heights, not a fixed number");
        // At 240 px of content every audio section (no Generate) fits alone or with More.
        double[] audio = { 110, 150, 190, 40 };
        double[]?[] audioMore = { null, null, new double[] { 30 }, null };
        bool fitsAll = true;
        for (int i = 0; i < audio.Length; i++) fitsAll &= PanelSections.Choose(audio, i, -1, 240, gap, audioMore, moreRow).Height <= 240;
        yield return (fitsAll, "sections: at 240 px no audio section needs a scroll bar");
        yield return (PanelSections.IndexOf(new[] { "Clip", "Notes" }, "Notes", 0) == 1 && PanelSections.IndexOf(new[] { "Clip", "Notes" }, "Old", 0) == 0,
            "sections: an unknown remembered section falls back to the default");

        // ---- BeatText (specs/125, US10) ---------------------------------------------------
        bool beatRoundTrip = true;
        foreach (int bpb in new[] { 3, 4, 7 })
            for (double b = 0; b < 40; b += 0.25)
            {
                beatRoundTrip &= BeatText.ParsePosition(BeatText.Position(b, bpb, Inv), bpb) is double p && Near(p, b);
                beatRoundTrip &= BeatText.ParseDuration(BeatText.Duration(b, bpb, Inv), bpb) is double d && Near(d, b);
            }
        yield return (beatRoundTrip, "beats: every shown start and length reads back as the same value");
        yield return (BeatText.ParsePosition("9", 4) is double bar9 && Near(bar9, 32)
                      && BeatText.ParseDuration("0.2", 4) is double twoBeats && Near(twoBeats, 2),
            "beats: the trailing parts can be left out");
        yield return (BeatText.ParsePosition("0.1.1", 4) is null && BeatText.ParsePosition("1.5.1", 4) is null
                      && BeatText.ParseDuration("1.4.0", 4) is null && BeatText.ParseDuration("x", 4) is null,
            "beats: a bar before 1, a beat past the bar or text is refused");

        // ---- ClipStripLayout (specs/125, US7) -------------------------------------------
        // 30 clips of one track, one bar each, two of them overlapping a neighbour.
        var oneTrack = new List<Nota.Application.Editing.ClipStripLayout.Bar>();
        for (int c = 0; c < 30; c++) oneTrack.Add(new(7, c, c * 4, c * 4 + 4, false));
        oneTrack[10] = oneTrack[10] with { End = 46 };   // over clip 11
        oneTrack[20] = oneTrack[20] with { End = 86 };   // over clip 21
        var strip = Nota.Application.Editing.ClipStripLayout.Build(oneTrack, 7, Array.Empty<int>());
        yield return (strip.RowCount == 1 && strip.Rows.All(r => r == 0), "strip: one track's clips share one row");
        yield return (strip.Overlaps.Count == 2 && strip.Overlaps.All(o => o.Count == 2)
                      && Near(strip.Overlaps[0].Start, 44) && Near(strip.Overlaps[0].End, 46),
            "strip: overlapping clips are layered with a count of 2");
        // Edited track 1 plus five reference tracks: three rows, three behind "+N".
        var many = new List<Nota.Application.Editing.ClipStripLayout.Bar> { new(1, 0, 0, 8, false) };
        for (int t = 2; t <= 6; t++) many.Add(new(t, 0, 0, 8, true));
        var capped = Nota.Application.Editing.ClipStripLayout.Build(many, 1, new[] { 6, 5, 4, 3, 2 });
        yield return (capped.RowCount == 3 && capped.RowTracks.SequenceEqual(new[] { 1, 6, 5 })
                      && capped.OverflowTracks.SequenceEqual(new[] { 4, 3, 2 }) && capped.Rows[1] == -1,
            "strip: at most three rows, the edited track first, the rest overflow in order");
        // A repeated click on a layered spot steps down and wraps to the top.
        int top = strip.Pick(0, 45, -1), below = strip.Pick(0, 45, top), again = strip.Pick(0, 45, below);
        yield return (top == 11 && below == 10 && again == 11 && strip.Pick(0, 2, -1) == 0 && strip.Pick(0, 500, -1) == -1,
            "strip: a click picks the top clip, a second click the one below, then the top again");
    }
}
