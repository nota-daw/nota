// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Piano Roll note drag across a reload (#617, run with --piano-roll-stretch): a Move drag keeps
// the note indices it took at the press. A reload that brings fewer notes mid-drag used to leave
// the next pointer move indexing past the list, which killed the app. The drag now ends as Esc
// would: the notes before the press come back and nothing is committed.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nota.App;
using Nota.Application.Editing;
using Nota.Engine;

internal static class DragReloadChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Invoke(object obj, string name, params object?[] values) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, values);
    private static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }

        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(0, 4);
        MidiNote[] original = [new(60, 1, 1, 0.8f), new(62, 2, 1, 0.8f)];
        track.Clips.SetNotes(clip, original);
        engine.History.Clear();

        int commits = 0;
        void Write(IReadOnlyList<ClipNotes> changed)
        {
            foreach (var c in changed) engine.Tracks.FindById(c.TrackId)!.Clips.SetNotes(c.ClipIndex, c.Notes.ToArray());
        }
        var set = new ClipSet([new OpenClip(track.Id, clip, 0, 4)], track.Id, clip);
        var roll = new PianoRollView
        {
            CommitClips = (changed, _) => { commits++; Write(changed); },
            CommitClipsLive = Write,   // the live path MainWindow streams a drag through
        };
        void Load() => roll.SetClips(set, [new ClipNotes(track.Id, clip, track.Clips.GetNotes(clip))],
            _ => Avalonia.Media.Brushes.SteelBlue);
        Load();
        var host = new Window { Width = 1200, Height = 700, Content = roll };
        host.Show();
        pump();
        var grid = Prop<Control>(roll, "_gridControl");
        double ppb() => Prop<double>(roll, "PixelsPerBeat");
        // The body of the note at 62@2, below the velocity strip at the top of its row.
        var press = grid.TranslatePoint(new Point((double)Invoke(grid, "BeatToX", 2.5)!,
            (double)Invoke(grid, "PitchToY", 62)! + Prop<double>(roll, "RowH") * 0.75), host)!.Value;
        string Shape(IEnumerable<MidiNote> ns) => string.Join(" ", ns.Select(n => FormattableString.Invariant($"{n.Pitch}@{n.StartBeat:0.###}")));
        string View() => Shape(Prop<List<MidiNote>>(roll, "_notes"));
        string Engine() => Shape(track.Clips.GetNotes(clip));

        host.MouseDown(press, MouseButton.Left, RawInputModifiers.None);
        pump();
        host.MouseMove(press + new Vector(ppb(), 0), RawInputModifiers.LeftMouseButton);
        pump();
        string moving = View();
        Check(moving == "60@1 62@3" && Engine() == "60@1 62@3", $"#617 a Move drag previews live ({moving} | engine {Engine()})");

        // Mid-drag the clip reloads with one note fewer (an edit landed meanwhile).
        track.Clips.SetNotes(clip, [original[0]]);
        Load();
        pump();
        Exception? thrown = null;
        try
        {
            host.MouseMove(press + new Vector(2 * ppb(), 0), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseUp(press + new Vector(2 * ppb(), 0), MouseButton.Left, RawInputModifiers.None);
            pump();
        }
        catch (Exception ex) { thrown = ex; }
        Check(thrown is null, $"#617 a pointer move after a reload with fewer notes does not throw ({thrown?.GetType().Name}: {thrown?.Message})");
        // The other edit removed the held note. Writing the press back would undo that edit without an undo step.
        Check(commits == 0 && View() == "60@1" && Engine() == "60@1",
            $"#617 the stale drag ends without bringing back the note the edit removed, nothing committed ({View()} | engine {Engine()} | {commits} commits)");
        Check(!(bool)Prop<object>(grid, "IsEditingNotes"), "#617 the drag is over");

        // #1474: a Ctrl drag holds copies appended after the press, a Draw click the note it added.
        // Neither is stale, so the release must keep them, as one undo step.
        track.Clips.SetNotes(clip, original);
        engine.History.Clear();
        Load();
        pump();
        commits = 0;
        // Away from the press above: a second one at the same place is a double-click, which deletes the note.
        press += new Vector(-0.25 * ppb(), 0);
        host.MouseDown(press, MouseButton.Left, RawInputModifiers.Control);
        pump();
        foreach (double beats in new[] { 0.5, 1.0 })
        {
            host.MouseMove(press + new Vector(beats * ppb(), 0), RawInputModifiers.LeftMouseButton | RawInputModifiers.Control);
            pump();
        }
        string copying = View();
        host.MouseUp(press + new Vector(ppb(), 0), MouseButton.Left, RawInputModifiers.Control);
        pump();
        Check(commits == 1 && Engine().Split(' ').Order().SequenceEqual(new[] { "60@1", "62@2", "62@3" }),
            $"#1474 a Ctrl drag leaves the copy and the original ({copying} | engine {Engine()} | {commits} commits)");

        host.Close();
        return ran;
    }
}
