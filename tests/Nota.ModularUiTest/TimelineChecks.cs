// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Nota.App;
using Nota.Engine;
using EngineTarget = Nota.Engine.AutomationTarget;

// Zoom, scroll and rows of the real timeline (#1247, 041).
internal static class TimelineChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        foreach (bool mapped in new[] { false, true }) Viewport(check, pump, mapped);
        Rows(check, pump);
    }

    private static double X(ArrangementView view, double beat) => (double)EnvelopeEditingChecks.Invoke(view, "BeatToX", beat)!;

    private static void Viewport(Action<bool, string> check, Action pump, bool mapped)
    {
        string axis = mapped ? "with a tempo change" : "at one tempo";
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        for (int i = 0; i < 8; i++) track.Clips.AddMidi(i * 16, 8);
        if (mapped)
        {
            int tempo = engine.MasterTrack.Automation.Add(EngineTarget.Tempo);
            engine.MasterTrack.Automation.SetPoints(tempo, [new(0, 90), new(32, 90), new(33, 150)]);
        }
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1000, Height = 400, Content = view };
        window.Show();
        view.Refresh();
        pump();
        check(engine.Transport.IsTempoAutomated == mapped, $"the timeline runs {axis}");
        view.SetSelection([(track.Id, 1), (track.Id, 2)]);
        engine.History.Clear();
        bool Selected() => view.IsSelected(track.Id, 1) && view.IsSelected(track.Id, 2) && !view.IsSelected(track.Id, 0) && !engine.History.CanUndo;

        view.ScrollByBeats(20);
        pump();
        double anchor = 36, before = X(view, anchor), start = view.ScrollBeats, worst = 0;
        foreach (double factor in new[] { 1.25, 1.25, 1.6, 0.64, 0.625 })
        {
            view.ZoomAtBeat(factor, anchor);
            pump();
            worst = Math.Max(worst, Math.Abs(X(view, anchor) - before));
        }
        check(worst < 1e-3, $"zoom keeps the beat under the pointer in place {axis} (moved {worst:0.######} px)");
        check(Math.Abs(view.ScrollBeats - start) < 1e-6 && Selected(), $"zooming in and back restores the scroll and keeps the selection {axis}");
        view.ScrollByBeats(10_000);
        pump();
        double width = EnvelopeEditingChecks.Prop<Control>(view, "_lanes").Bounds.Width, end = X(view, EnvelopeEditingChecks.Prop<double>(view, "_totalBeats"));
        check(Math.Abs(end - width) < 1e-3 && Selected(), $"scrolling stops with the project's end at the right edge {axis} (off by {end - width:0.######} px)");
        view.ScrollByBeats(-10_000);
        check(view.ScrollBeats == 0 && Selected(), $"scrolling back stops at the start {axis}");
        window.Close();
        pump();
    }

    private static void Rows(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var group = engine.Tracks.AddGroup();
        var tracks = Enumerable.Range(0, 4).Select(_ => engine.Tracks.AddInstrument()).ToArray();
        engine.Tracks.SetGroup(tracks[0], group);
        engine.Tracks.SetGroup(tracks[1], group);
        foreach (var t in tracks) t.Clips.AddMidi(0, 4);
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1000, Height = 600, Content = view };
        window.Show();
        view.Refresh();
        view.SetTrackHeights([tracks[2].Id], 128);
        pump();
        int IdAt(double y) => view.RowAtY(y) is >= 0 and var row ? view.Tracks[row].Id : -1;
        double Middle(Track t) => Enumerable.Range(0, view.Tracks.Count).Where(i => view.Tracks[i].Id == t.Id).Select(i => (view.RowTop(i) + view.RowTop(i + 1)) / 2).Single();
        bool Matches() => view.Tracks.Select((t, i) => (t.Id, Y: (view.RowTop(i) + view.RowTop(i + 1)) / 2)).All(r => IdAt(r.Y) == r.Id)
            && IdAt(view.RowsHeight) == -1 && view.RowTop(view.Tracks.Count) == view.RowsHeight;
        check(view.Tracks.Count == 5 && Matches(), "every row is found under its own middle");

        double tall = Middle(tracks[2]), last = Middle(tracks[3]);
        view.SetCollapsedGroups([group.Id]);
        pump();
        check(view.Tracks.Count == 3 && Matches() && Middle(tracks[2]) < tall, "a folded group's rows leave the table and the rest move up");
        view.SetCollapsedGroups([]);
        pump();
        check(view.Tracks.Count == 5 && Matches() && Middle(tracks[2]) == tall, "unfolding puts every row back at its height");

        // A clip is held on the last row when the tall track above it goes away.
        var lanes = EnvelopeEditingChecks.Prop<Control>(view, "_lanes");
        var mouse = new EnvelopeEditingChecks.Mouse(window, lanes, pump);
        mouse.Down(new Point(X(view, 2), last));
        mouse.Drag(new Point(X(view, 6), last));
        engine.Tracks.Remove(tracks[2]);
        view.Refresh();
        pump();
        engine.History.Clear();
        mouse.Drag(new Point(X(view, 7), last));
        mouse.Up(new Point(X(view, 7), last));
        bool Home(Track t) => t.Clips.TryGetSnapshot(0, out var c) && c.StartBeat == 0 && !t.Clips.TryGetSnapshot(1, out _);
        check(Matches() && view.Tracks.Count == 4 && IdAt(last) == -1, "a removed track's row is gone, and the old place of the last row is empty");
        check(new[] { tracks[0], tracks[1], tracks[3] }.All(Home) && !engine.History.CanUndo, "a clip held while a track is removed is not dropped on the row that took its place");
        window.Close();
        pump();
    }
}
