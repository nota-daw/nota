// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

// Trims and take swipes in the real lanes (#1247, 039): the preview against the commit, linked
// partners under one undo, and a gesture the window's focus loss cancels.
internal static class LaneEditChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Invoke(object obj, string name, params object?[] values) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, values);
    private static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;
    private const Avalonia.Input.MouseButton Left = Avalonia.Input.MouseButton.Left;
    private const Avalonia.Input.RawInputModifiers Held = Avalonia.Input.RawInputModifiers.LeftMouseButton;

    internal static void Run(Action<bool, string> check, Action pump, string scratch)
    {
        TrimPreview(check, pump, scratch);
        LinkedTrim(check, pump);
        TakeSwipe(check, pump);
        BlockEdits(check, pump, scratch);
    }

    private static void TrimPreview(Action<bool, string> check, Action pump, string scratch)
    {
        Directory.CreateDirectory(scratch);
        string path = Path.Combine(scratch, "trim.wav");
        // At 120 BPM each beat occupies 24,000 frames. Place two quarter-beat
        // bursts at song beats 3.25 and 4.5, matching the MIDI notes below.
        var samples = new float[96000];
        foreach (int start in new[] { 30000, 60000 })
            for (int i = start; i < start + 6000; ++i)
                samples[i] = (i / 24 % 2 == 0) ? 0.9f : -0.9f;
        using (var writer = new WavWriter(path, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(samples, samples.Length);
        EditorGrids.Shared.Set(EditorKind.Arrangement, new GridSetting { Adaptive = false, FixedIndex = 3 });
        foreach (bool midi in new[] { false, true })
        foreach (bool left in new[] { false, true })
        {
            using var trimEngine = new Engine();
            trimEngine.Transport.SetBpm(120);
            var track = midi ? trimEngine.Tracks.AddInstrument() : trimEngine.Tracks.AddAudio();
            int clip = midi ? track.Clips.AddMidi(2, 4) : track.Clips.AddAudio(path, 2);
            if (midi)
                track.Clips.SetNotes(clip, [new MidiNote(64, 1.25, 0.25, 1f), new MidiNote(64, 2.5, 0.25, 1f)]);
            var timeline = new ArrangementView(trimEngine);
            var host = new Window { Width = 1000, Height = 500, Content = timeline };
            host.Show();
            pump();
            var lanes = Prop<Control>(timeline, "_lanes");
            double y = (double)Invoke(timeline, "RowTop", 1)! / 2;
            Point At(double beat) => lanes.TranslatePoint(new Point((double)Invoke(timeline, "BeatToX", beat)!, y), host)!.Value;
            bool Visible(double length) => timeline.FindClipVM(track.Id, clip) is { } shown
                && Math.Abs(shown.LengthBeats - length) < 1e-6 && Math.Abs(shown.StartBeat - (left ? 6 - length : 2)) < 1e-6;
            bool Committed(double length) => track.Clips.TryGetSnapshot(clip, out var info) && Math.Abs(info.LengthBeats - length) < 1e-6;
            string label = $"{(midi ? "MIDI" : "Audio")} {(left ? "left" : "right")}";
            void CheckContent(bool shortened)
            {
                using var frame = host.CaptureRenderedFrame()!;
                using var stream = new MemoryStream();
                frame.Save(stream);
                using var bitmap = SkiaSharp.SKBitmap.Decode(stream.ToArray());
                // Compare each marker with the quiet column beside it, below the label.
                // This avoids depending on theme colours or an exact note height.
                bool HasMarker(double beat, double quiet)
                {
                    var marker = At(beat);
                    int x = (int)marker.X, background = (int)At(quiet).X;
                    int rows = 0;
                    for (int row = (int)marker.Y; row < (int)(marker.Y + y) - 4; ++row)
                    {
                        var a = bitmap.GetPixel(x, row);
                        var b = bitmap.GetPixel(background, row);
                        if (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue) > 80)
                            ++rows;
                    }
                    return rows >= (midi ? 2 : 6);
                }
                check(HasMarker(3.375, 3.75) == (!shortened || !left)
                    && HasMarker(4.625, 4.25) == (!shortened || left),
                    $"{label} renders only the markers inside the {(shortened ? 2 : 3)}-beat preview at their song positions");
            }
            var edge = At(left ? 2.01 : 5.99);
            host.MouseMove(edge, Avalonia.Input.RawInputModifiers.Alt);
            pump();
            check(ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Stretch)), $"{label} shows the clock at an Alt edge");
            host.MouseMove(edge);
            pump();
            check(!ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Stretch)), $"{label} restores trim");
            host.KeyPressQwerty(Avalonia.Input.PhysicalKey.AltLeft, Avalonia.Input.RawInputModifiers.Alt);
            pump();
            check(ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Stretch)), $"{label} shows the clock when Alt goes down over a resting pointer");
            host.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.AltLeft, Avalonia.Input.RawInputModifiers.None);
            pump();
            check(!ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Stretch)), $"{label} restores trim when Alt goes up");
            if (!left && midi)
            {
                var corner = new Point(edge.X, edge.Y + y - 4);
                host.MouseMove(corner);
                pump();
                check(ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Loop)), "lower-right corner loops");
                host.MouseMove(corner, Avalonia.Input.RawInputModifiers.Alt);
                pump();
                check(ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Stretch)), "Alt overrides the loop corner");
                host.MouseMove(edge);
            }
            var target = At(left ? 3.01 : 4.99);
            const Avalonia.Input.MouseButton button = Avalonia.Input.MouseButton.Left;
            const Avalonia.Input.RawInputModifiers held = Avalonia.Input.RawInputModifiers.LeftMouseButton;
            host.MouseDown(edge, button);
            timeline.Refresh(rebuildHeaders: false);
            host.MouseMove(target, held);
            pump();
            check(Visible(3) && Committed(4), $"{label} previews after a refresh at press");
            CheckContent(shortened: false);
            timeline.Refresh(rebuildHeaders: false);
            check(Visible(3) && Committed(4), $"{label} keeps its preview across a live refresh");
            CheckContent(shortened: false);
            host.MouseMove(At(4), held);
            pump();
            check(Visible(2) && Committed(4), $"{label} keeps following the pointer");
            CheckContent(shortened: true);
            host.MouseMove(target, held);
            pump();
            check(Visible(3) && Committed(4), $"{label} extends again before release");
            CheckContent(shortened: false);
            host.MouseUp(target, button);
            pump();
            check(Visible(3) && Committed(3), $"{label} commits the visible result");
            check(trimEngine.History.Undo() && Committed(4), $"{label} takes one undo");
            var partner = trimEngine.Tracks.AddInstrument();
            int other = partner.Clips.AddMidi(2, 4);
            timeline.Refresh();
            timeline.SetSelection([(track.Id, clip), (partner.Id, other)]);
            // Press the opposite edge so the headless pointer does not send a double-click.
            host.MouseDown(At(left ? 5.99 : 2.01), button);
            host.MouseMove(At(4), held);
            pump();
            timeline.Refresh(rebuildHeaders: false);
            check(timeline.FindClipVM(partner.Id, other)?.LengthBeats == 2, $"{label} retains a selected partner preview");
            check((bool)Invoke(lanes, "CancelGesture")! && Visible(4) && Committed(4)
                && timeline.FindClipVM(partner.Id, other)?.LengthBeats == 4, $"{label} cancels after refresh");
            host.MouseUp(At(4), button);
            if (midi && left)
            {
                timeline.ShowOverview = true;
                pump();
                var bar = Prop<Control>(timeline, "_overview");
                double middle = bar.Bounds.Width * timeline.ViewportBeats / timeline.OverviewSpan / 2;
                var inside = bar.TranslatePoint(new Point(middle, bar.Bounds.Height / 2), host)!.Value;
                bool Shows(EditIcon icon) => ReferenceEquals(bar.Cursor, bar.EditCursor(icon));
                host.MouseMove(inside);
                check(Shows(EditIcon.Grab), "viewport interior offers a grab");
                host.MouseDown(inside, button);
                check(Shows(EditIcon.Grabbing), "grabbing closes the hand");
                host.MouseMove(inside + new Vector(0, 10), held);
                check(Shows(EditIcon.ZoomIn), "downward overview drag zooms in");
                host.MouseMove(inside - new Vector(0, 10), held);
                check(Shows(EditIcon.ZoomOut), "upward overview drag zooms out");
                host.MouseUp(inside, button);
                pump();
                check(Shows(EditIcon.Grab), "release restores the open hand");
            }
            host.Close();
        }
    }

    private static void LinkedTrim(Action<bool, string> check, Action pump)
    {
        EditorGrids.Shared.Set(EditorKind.Arrangement, new GridSetting { Adaptive = false, FixedIndex = 3 });
        using var engine = new Engine();
        engine.Audio.Stop();
        var group = engine.Tracks.AddGroup();
        var a = engine.Tracks.AddInstrument();
        var b = engine.Tracks.AddInstrument();
        var free = engine.Tracks.AddInstrument();
        engine.Tracks.SetGroup(a, group);
        engine.Tracks.SetGroup(b, group);
        foreach (var t in new[] { a, b, free }) { t.Clips.AddMidi(4, 4); t.Clips.AddMidi(8, 4); }
        group.SetEditLink(true);
        engine.History.Clear();
        var view = new ArrangementView(engine);
        var host = new Window { Width = 1200, Height = 700, Content = view };
        host.Show();
        pump();
        var lanes = Prop<Control>(view, "_lanes");
        int RowOf(Track t) => Prop<System.Collections.IList>(view, "_tracks").Cast<object>().ToList().FindIndex(r => Prop<int>(r, "Id") == t.Id);
        Point At(double beat, Track t)
        {
            double y = ((double)Invoke(view, "RowTop", RowOf(t))! + (double)Invoke(view, "RowTop", RowOf(t) + 1)!) / 2;
            return lanes.TranslatePoint(new Point((double)Invoke(view, "BeatToX", beat)!, y), host)!.Value;
        }
        (double, double) Shown(Track t, int clip) => view.FindClipVM(t.Id, clip) is { } vm ? (Math.Round(vm.StartBeat, 6), Math.Round(vm.LengthBeats, 6)) : default;
        (double, double) Stored(Track t, int clip) => t.Clips.TryGetSnapshot(clip, out var c) ? (Math.Round(c.StartBeat, 6), Math.Round(c.LengthBeats, 6)) : default;

        // Trim the first clip's left edge on a linked track: its partner previews and lands with it.
        host.MouseDown(At(4.02, a), Left);
        host.MouseMove(At(6.02, a), Held);
        pump();
        var preview = (Shown(a, 0), Shown(b, 0));
        check(preview == ((6.0, 2.0), (6.0, 2.0)) && Stored(a, 0) == (4.0, 4.0) && Stored(b, 0) == (4.0, 4.0) && !engine.History.CanUndo,
            $"a linked trim previews on both tracks before the engine changes {preview}");
        host.MouseUp(At(6.02, a), Left);
        pump();
        check((Stored(a, 0), Stored(b, 0)) == preview && Stored(free, 0) == (4.0, 4.0), "a linked trim commits what it previewed, on the linked tracks only");
        check(engine.History.Undo() && Stored(a, 0) == (4.0, 4.0) && Stored(b, 0) == (4.0, 4.0) && !engine.History.CanUndo,
            "one undo restores every clip of a linked trim");
        view.Refresh();
        pump();

        // Two neighbours of one track growing right: the later clip moves first, so neither is cut.
        view.SetSelection([(free.Id, 0), (free.Id, 1)]);
        host.MouseDown(At(11.98, free), Left);
        host.MouseMove(At(13.98, free), Held);
        pump();
        var grown = (Shown(free, 0), Shown(free, 1));
        view.CancelActiveGesture();
        host.MouseUp(At(13.98, free), Left);
        pump();
        check(grown == ((4.0, 6.0), (8.0, 6.0)) && Shown(free, 0) == (4.0, 4.0) && Shown(free, 1) == (8.0, 4.0) && !engine.History.CanUndo,
            $"focus loss during a trim of several clips puts every edge back {grown}");
        host.Close();
    }

    private static void TakeSwipe(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetBpm(120);
        engine.Transport.SetMetronome(false);
        engine.Transport.SetLoop(true, 0, 4);
        engine.RenderOffline(new float[512], 256, 48000);
        var track = engine.Tracks.AddAudio();
        const int frames = 2 * 4 * 24000;   // two passes over a one-bar loop
        var recorded = new float[frames * 2];
        for (int i = 0; i < recorded.Length; i++) recorded[i] = i < frames ? 0.2f : 0.4f;
        check(track.RunTakeRecordTest(recorded, frames, 0), "two loop passes record as takes");
        engine.History.Clear();
        var view = new ArrangementView(engine);
        var host = new Window { Width = 1200, Height = 700, Content = view };
        host.Show();
        pump();
        Prop<HashSet<int>>(view, "_takesOpen").Add(track.Id);
        view.Refresh();
        pump();
        var lanes = Prop<Control>(view, "_lanes");
        var row = Prop<System.Collections.IList>(view, "_tracks")[0]!;
        var takes = Prop<System.Collections.IList>(row, "Takes");
        double top = (double)Invoke(view, "RowTop", 0)! + (double)Invoke(view, "ClipAreaHeightAt", 0)!;
        double laneHeight = (double)typeof(ArrangementView).GetField("TakeLaneH", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Point At(double beat, int lane) => lanes.TranslatePoint(new Point((double)Invoke(view, "BeatToX", beat)!, top + (lane + 0.5) * laneHeight), host)!.Value;
        string Comp()
        {
            var parts = new List<(double Start, double Length)>();
            for (int i = 0; track.Clips.TryGetSnapshot(i, out var c); i++) parts.Add((c.StartBeat, c.LengthBeats));
            return string.Join(" ", parts.Order().Select(p => $"{p.Start:0.###}+{p.Length:0.###}"));
        }
        // The take each part plays, in song order.
        int[] Playing()
        {
            var parts = new List<(double Start, int Take)>();
            for (int i = 0; track.Clips.TryGetSnapshot(i, out var c); i++) parts.Add((c.StartBeat, track.GetClipTakeId(i)));
            return [.. parts.Order().Select(p => p.Take)];
        }
        int[] laneTakes = [.. takes.Cast<object>().Select(t => Prop<int>(t, "Id"))];
        string before = Comp();
        int[] playedBefore = Playing();
        check(takes.Count == 2 && before == "0+4", $"the newest take plays until one is swiped ({takes.Count} takes, comp {before})");

        host.MouseDown(At(1, 0), Left);
        host.MouseUp(At(1, 0), Left);
        pump();
        check(Comp() == before && !engine.History.CanUndo, "a click on a take lane leaves the comp alone");

        host.MouseDown(At(1, 0), Left);
        host.MouseMove(At(3, 0), Held);
        pump();
        bool swiping = Prop<bool>(lanes, "IsGesturing");
        view.CancelActiveGesture();
        host.MouseMove(At(3.5, 0), Held);
        host.MouseUp(At(3.5, 0), Left);
        pump();
        check(swiping && !Prop<bool>(lanes, "IsGesturing") && Comp() == before && !engine.History.CanUndo, "focus loss cancels a take swipe, and the release comps nothing");

        // Swiped back to front, released over the playing take: the comp stays on the pressed take.
        int playing = playedBefore[0], playingLane = Array.IndexOf(laneTakes, playing), pressedLane = 1 - playingLane;
        int pressed = laneTakes[pressedLane];
        check(playedBefore.Length == 1 && playingLane >= 0 && pressed != playing, $"one take plays and the other waits in its lane (lanes {string.Join(", ", laneTakes)}, playing {playing})");
        host.MouseDown(At(3, pressedLane), Left);
        host.MouseMove(At(1, playingLane), Held);
        host.MouseUp(At(1, playingLane), Left);
        pump();
        check(Comp() == "0+1 1+2 3+1" && Playing().SequenceEqual([playing, pressed, playing]),
            $"a swipe comps the take it was pressed on over the swiped beats ({Comp()}, takes {string.Join(", ", Playing())})");
        check(engine.History.Undo() && Comp() == before && Playing().SequenceEqual(playedBefore) && !engine.History.CanUndo, "one undo restores the comp and the take it played");
        host.Close();
    }

    // The edits that act on a selection as a block: rows of a folded group, arrow keys, the
    // marquee and an audio clip dropped on an instrument.
    private static void BlockEdits(Action<bool, string> check, Action pump, string scratch)
    {
        EditorGrids.Shared.Set(EditorKind.Arrangement, new GridSetting { Adaptive = false, FixedIndex = 3 });
        Directory.CreateDirectory(scratch);
        string wave = Path.Combine(scratch, "lane-edit.wav");
        using (var writer = new WavWriter(wave, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(new float[96000], 96000);
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetBpm(120);
        var outer = engine.Tracks.AddGroup();
        var shown = engine.Tracks.AddInstrument();
        var inner = engine.Tracks.AddGroup();
        var hidden = engine.Tracks.AddInstrument();
        var other = engine.Tracks.AddInstrument();
        var audio = engine.Tracks.AddAudio();
        var sampler = engine.Tracks.AddInstrument(InstrumentKind.Sampler);
        engine.Tracks.SetGroup(shown, outer);
        engine.Tracks.SetGroup(inner, outer);
        engine.Tracks.SetGroup(hidden, inner);
        foreach (var t in new[] { shown, hidden, other }) t.Clips.AddMidi(4, 4);
        audio.Clips.AddAudio(wave, 4);
        outer.SetEditLink(true);
        engine.History.Clear();
        var view = new ArrangementView(engine);
        var host = new Window { Width = 1200, Height = 900, Content = view };
        host.Show();
        view.SetCollapsedGroups([inner.Id]);
        view.Refresh();
        pump();
        var lanes = Prop<Control>(view, "_lanes");
        int RowOf(Track t) => Prop<System.Collections.IList>(view, "_tracks").Cast<object>().ToList().FindIndex(r => Prop<int>(r, "Id") == t.Id);
        Point At(double beat, Track t)
        {
            double y = ((double)Invoke(view, "RowTop", RowOf(t))! + (double)Invoke(view, "RowTop", RowOf(t) + 1)!) / 2;
            return lanes.TranslatePoint(new Point((double)Invoke(view, "BeatToX", beat)!, y), host)!.Value;
        }
        (double, double) Stored(Track t) => t.Clips.TryGetSnapshot(0, out var c) ? (Math.Round(c.StartBeat, 6), Math.Round(c.LengthBeats, 6)) : default;
        void Reset() { while (engine.History.CanUndo) engine.History.Undo(); engine.History.Clear(); view.Refresh(); pump(); }

        check(RowOf(shown) >= 0 && RowOf(hidden) < 0, "a folded inner group hides its track's row");
        host.MouseDown(At(7.98, shown), Left);
        host.MouseMove(At(5.98, shown), Held);
        host.MouseUp(At(5.98, shown), Left);
        pump();
        check(Stored(shown) == (4.0, 2.0) && Stored(hidden) == (4.0, 2.0) && Stored(other) == (4.0, 4.0),
            $"a linked trim reaches the partner on a folded row ({Stored(shown)}, {Stored(hidden)})");
        check(engine.History.Undo() && Stored(shown) == (4.0, 4.0) && Stored(hidden) == (4.0, 4.0) && !engine.History.CanUndo,
            "one undo restores the shown and the folded clip");
        Reset();

        Invoke(view, "Select", shown.Id, 0, false, true);
        bool nudged = view.NudgeSelectedClips(1, fine: false);
        double by = Stored(shown).Item1 - 4;
        check(nudged && by > 0 && Stored(hidden).Item1 == 4 + by && Stored(other) == (4.0, 4.0), $"an arrow key nudges the clip and its partner together ({by})");
        check((bool)Invoke(view, "IsLinkedPartner", hidden.Id, 0)! && !(bool)Invoke(view, "IsLinkedPartner", shown.Id, 0)!,
            "after the nudge the partner is still a partner and the picked clip still picked");
        check(engine.History.Undo() && Stored(shown).Item1 == 4 && Stored(hidden).Item1 == 4 && !engine.History.CanUndo, "one undo takes the nudge back");
        Reset();

        Invoke(view, "Select", shown.Id, 0, false, false);
        view.NudgeSelectedClips(1, fine: false);
        check(Stored(shown).Item1 > 4 && Stored(hidden).Item1 == 4 && view.IsPickedAlone(shown.Id, 0), "a clip picked alone moves alone and stays picked alone");
        Reset();

        view.SetSelection([]);
        host.MouseDown(At(2, shown), Left);
        host.MouseMove(At(5, other), Held);
        pump();
        host.MouseUp(At(5, other), Left);
        pump();
        check(view.IsSelected(shown.Id, 0) && view.IsSelected(other.Id, 0) && !view.IsSelected(audio.Id, 0) && !engine.History.CanUndo,
            "a marquee selects the clips it crosses and edits nothing");

        var loaded = new List<(string? Path, int Track)>();
        view.SampleToInstrument += (item, track) => loaded.Add((item.Path, track));
        view.SetSelection([(audio.Id, 0)]);
        host.MouseDown(At(5, audio), Left);
        host.MouseMove(At(5, sampler), Held);
        pump();
        host.MouseUp(At(5, sampler), Left);
        pump();
        check(loaded.Count == 1 && loaded[0].Track == sampler.Id && Stored(audio).Item1 == 4 && !engine.History.CanUndo,
            $"an audio clip dropped on a sampler loads there and stays in its lane ({string.Join(", ", loaded)})");
        host.Close();
    }
}
