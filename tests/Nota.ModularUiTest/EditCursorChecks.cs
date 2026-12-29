// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The edit cursor in the window (specs/158, #1560): real clicks and keys while the transport runs,
// after Stop, with Follow on and with the cursor out of view.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class EditCursorChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump, string scratch, string? shots)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        Directory.CreateDirectory(scratch);
        string wave = Path.Combine(scratch, "cursor.wav");
        using (var writer = new WavWriter(wave, 48000, 1, WavBitDepth.Float32))   // 8 s: 16 beats at 120
            writer.WriteFrames(Enumerable.Range(0, 384000).Select(i => (float)(Math.Sin(i * 0.02) * 0.7 * (1 - i % 24000 / 24000.0))).ToArray(), 384000);
        Track Add(string name)
        {
            var t = engine.Tracks.AddAudio();
            t.Name = name;
            t.Clips.AddAudio(wave, 0);
            return t;
        }
        Track drums = Add("Drums"), bass = Add("Bass"), voice = Add("Voice");
        bass.Clips.AddAudio(wave, 18);
        engine.Transport.SetBpm(120);
        engine.Transport.SetSections([new(0, 16, "Intro"), new(16, 16, "Verse")]);
        engine.History.Clear();

        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 860 };
        window.Show();
        pump();
        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        var cursor = timeline.EditCursor;
        T Part<T>(string name) => (T)typeof(ArrangementView).GetField(name, Flags)!.GetValue(timeline)!;
        timeline.Refresh();
        timeline.ReloadSections();
        timeline.SetTrackHeights([drums.Id, bass.Id, voice.Id], 64);
        pump();
        Control lanes = Part<Control>("_lanes"), ruler = Part<Control>("_ruler");
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

        var block = new float[1024];
        // One block, as the audio device would: a seek or a stop reaches the engine.
        void Settle()
        {
            engine.Diagnostics.RenderDeviceBlock(block, 512);
            timeline.SetPlayhead(engine.Transport.PositionBeats);
            pump();
        }
        void Press(Control on, double x, double y, RawInputModifiers keys = RawInputModifiers.None)
        {
            var at = on.TranslatePoint(new Point(x, y), window)!.Value;
            window.MouseMove(at, keys);
            window.MouseDown(at, MouseButton.Left, keys);
            window.MouseUp(at, MouseButton.Left, keys);
            Settle();
        }
        // A press a little off the beat, so the snap has something to do.
        void Lane(Track track, double beat, RawInputModifiers keys = RawInputModifiers.None)
        {
            int row = timeline.RowOfTrack(track.Id);
            Press(lanes, timeline.BeatToX(beat) + 1, timeline.RowTop(row) + timeline.ClipAreaHeightAt(row) - 14, keys);
        }
        void Key(PhysicalKey key, RawInputModifiers keys = RawInputModifiers.None)
        {
            window.KeyPressQwerty(key, keys);
            window.KeyReleaseQwerty(key, keys);
            pump();
        }
        // Plays on to at least this beat, as the audio device would.
        void PlayTo(double beat)
        {
            engine.Transport.Play();
            for (int i = 0; i < 4000 && engine.Transport.PositionBeats < beat; i++) engine.Diagnostics.RenderDeviceBlock(block, 512);
            Settle();
        }
        void Stop()
        {
            engine.Transport.Stop();
            Settle();
        }
        List<double> Starts(Track track)
        {
            var starts = new List<double>();
            for (int i = 0; track.Clips.TryGetSnapshot(i, out var c); i++) starts.Add(Math.Round(c.StartBeat, 3));
            starts.Sort();
            return starts;
        }
        string Said(Track track) => string.Join(" ", Starts(track));
        void Shot(string name)
        {
            if (shots is null) return;
            Directory.CreateDirectory(shots);
            foreach (string theme in new[] { "studio-light", "studio-dark" })
            {
                NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
                pump();
                using var frame = window.CaptureRenderedFrame()!;
                frame.Save(Path.Combine(shots, $"{name}-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }
        // The palette's name and the menu's, which must agree.
        var item = (NativeMenuItem)typeof(MainWindow).GetMethod("MenuItemFor", Flags)!.Invoke(window, ["edit.split"])!;
        string SplitName() => window.CommandsRegistry.Get("edit.split")!.Title is var title && item.Header == title ? title : $"{title} | {item.Header}";

        // ---- stopped: as before
        Lane(voice, 6);
        check(cursor.Beat is null && timeline.PlayheadBeats == 6, $"stopped, a click moves the playhead and places no cursor ({timeline.PlayheadBeats})");
        Lane(voice, 1);

        // ---- placing while playing
        PlayTo(5);
        double head = engine.Transport.PositionBeats;
        check(engine.Transport.IsPlaying && cursor.Beat is null && cursor.At == timeline.PlayheadBeats, "playing without a cursor, edits go to the playhead");
        Lane(bass, 8);
        check(cursor.Beat == 8 && timeline.SelectionCount == 1, $"playing, a click on a clip places the cursor on the grid and selects the clip ({cursor.Beat})");
        check(engine.Transport.IsPlaying && engine.Transport.PositionBeats - head is > 0 and < 0.1, "and playback runs on from where it was");
        check(SplitName() == Loc.T("commands.split_at_edit_cursor"), "Split names the edit cursor");
        Shot("clip");

        // ---- Split and Paste
        Key(PhysicalKey.E, command);
        check(Said(bass) == "0 8 18" && cursor.Beat == 8, $"Split cuts at the cursor, not at the playhead ({Said(bass)})");
        Shot("split");
        Lane(bass, 19);
        Key(PhysicalKey.C, command);
        Lane(voice, 20);
        check(cursor.Beat == 20 && timeline.SelectionCount == 0, "a click on an empty lane moves it there");
        PlayTo(7);
        Key(PhysicalKey.V, command);
        check(Said(voice) == "0 20", $"Paste lands at the cursor on the clicked track ({Said(voice)})");
        Shot("paste");
        Lane(drums, 4, command);
        Lane(drums, 6, RawInputModifiers.Shift);
        check(cursor.Beat == 20, "Ctrl-click and Shift-click leave it where it is");
        head = timeline.PlayheadBeats;
        Press(ruler, timeline.BeatToX(10) + 1, ruler.Bounds.Height - 4);
        check(cursor.Beat == 20 && timeline.PlayheadBeats is >= 10 and < 10.1 && head < 8, "a click on the ruler moves playback and leaves the cursor");
        check(timeline.MoveSectionAtPlayhead(later: true) == Loc.F("arrangement.sections.is_already_the_last_section", "Verse"),
            "section commands act on the section at the cursor");

        // ---- after Stop
        Stop();
        check(!engine.Transport.IsPlaying && cursor.Beat == 20, "it stays after Stop");
        Shot("stopped");
        double at = timeline.PlayheadBeats;
        PlayTo(at + 1);
        check(cursor.Beat == 20, "and through the next Play");
        Stop();
        Lane(bass, 17, RawInputModifiers.Shift);
        check(cursor.Beat == 20, "stopped, a Shift-click on an empty lane leaves it");
        Lane(drums, 3);
        check(cursor.Beat is null && timeline.PlayheadBeats == 3 && SplitName() == Loc.T("commands.split_at_playhead"), "stopped, the next lane click moves the playhead and removes it");
        Key(PhysicalKey.E, command);
        check(Said(drums) == "0 3", $"without it Split cuts at the playhead ({Said(drums)})");

        // ---- Esc
        PlayTo(4);
        Lane(bass, 2);
        check(cursor.Beat == 2 && timeline.SelectionCount == 1, "placed again");
        Key(PhysicalKey.Escape);
        check(cursor.Beat is null && timeline.SelectionCount == 0, "Esc clears the cursor and the selection at once");

        // ---- automation lanes: an empty place, and a selected range
        var envelope = voice.Automation;
        int volume = envelope.Add(Nota.Engine.AutomationTarget.Volume);
        envelope.SetPoints(volume, [new(5, 0.9f), new(7, 0.8f), new(9, 0.9f)]);
        timeline.AutoShown.Toggle(voice.Id);
        timeline.Refresh();
        pump();
        Lane(voice, 12);
        check(cursor.Beat == 12, $"a click in an automation lane places it ({cursor.Beat})");
        int row = timeline.RowOfTrack(voice.Id);
        double y = timeline.RowTop(row) + timeline.ClipAreaHeightAt(row) - 14;
        Point On(double beat) => lanes.TranslatePoint(new Point(timeline.BeatToX(beat) + 1, y), window)!.Value;
        window.MouseMove(On(6), RawInputModifiers.Shift);
        window.MouseDown(On(6), MouseButton.Left, RawInputModifiers.Shift);
        window.MouseMove(On(10), RawInputModifiers.Shift | RawInputModifiers.LeftMouseButton);
        window.MouseUp(On(10), MouseButton.Left, RawInputModifiers.Shift);
        pump();
        check(timeline.HasAutoSelection && cursor.Beat == 12, "selecting a range there leaves it");
        Key(PhysicalKey.C, command);
        Lane(voice, 8);
        check(!timeline.HasAutoSelection && cursor.Beat == 8, $"a click inside the range clears it and places the cursor ({cursor.Beat})");
        double before = timeline.PixelsPerBeat;
        timeline.ApplyOverviewView(80, 10);
        pump();
        Lane(voice, 14.5);
        timeline.ApplyOverviewView(12, 0);   // a grid coarser than the cursor's place
        pump();
        check(cursor.Beat == 14.5 && timeline.Snap(14.5) != 14.5, $"zooming out leaves it between the coarser grid's lines ({cursor.Beat}, {timeline.Snap(14.5)})");
        Key(PhysicalKey.V, command);
        double[] beats = [.. envelope.GetPoints(volume).Select(p => p.Beat)];
        check(beats.Contains(15.5) && beats.Contains(17.5), $"automation pastes at the cursor ({string.Join(" ", beats)})");
        timeline.ApplyOverviewView(before, 0);
        pump();
        timeline.AutoShown.Toggle(voice.Id);
        timeline.Refresh();
        pump();

        // ---- Follow
        cursor.Clear();
        timeline.FollowPlayhead = true;
        PlayTo(timeline.PlayheadBeats + 0.5);
        Lane(bass, 6);
        check(cursor.Beat == 6 && timeline.FollowSuspended, "placing it pauses Follow");
        timeline.RevealPlayhead();
        check(cursor.Beat == 6 && !timeline.FollowSuspended, "Show playhead resumes Follow and keeps it");
        timeline.FollowPlayhead = false;
        Lane(bass, 7);
        check(!timeline.FollowSuspended && !timeline.FollowPlayhead, "Follow that is off stays off");

        // ---- out of view: the arrow, beside the playhead's own
        double zoom = timeline.PixelsPerBeat;
        timeline.ApplyOverviewView(60, 40);
        pump();
        check(timeline.BeatToX(7) < 0 && timeline.PlayheadOffscreen() < 0, "both are out of view on the left");
        Shot("out-of-view");
        head = timeline.PlayheadBeats;
        Press(ruler, ArrangementEditCursor.ArrowZone * 1.5, ruler.Bounds.Height / 2);
        check(cursor.Beat == 7 && timeline.BeatToX(7) is >= 0 and < 800 && timeline.PlayheadBeats - head is > 0 and < 0.1, "its arrow brings it into view and moves neither");
        // Fast bars at the start, slow ones at the cursor: a beat is six times wider there.
        var master = engine.Tracks.FindById(engine.MasterTrackId)!.Automation;
        int tempo = master.Add(Nota.Engine.AutomationTarget.Tempo);
        master.SetPoints(tempo, [new(0, 240), new(20, 240), new(20.01, 40)]);
        timeline.Refresh();
        timeline.ApplyOverviewView(100, 28);
        pump();
        Lane(drums, 30);
        timeline.ApplyOverviewView(100, 0);
        pump();
        double wide = ruler.Bounds.Width;
        check(cursor.Beat == 30 && timeline.BeatToX(30) > wide, $"with a tempo change it is out of view on the right ({cursor.Beat})");
        double end = timeline.PlayheadOffscreen() > 0 ? 1.5 : 0.5;
        Press(ruler, wide - ArrangementEditCursor.ArrowZone * end, ruler.Bounds.Height / 2);
        check(timeline.BeatToX(30) is var x && x > 0 && x < wide, $"and the arrow still brings it into view ({x:0} of {wide:0})");
        timeline.ApplyOverviewView(zoom, 0);

        // ---- another project
        timeline.ResetFollowRange();
        check(cursor.Beat is null, "another project starts without one");
        Stop();
        window.Close();
    }
}
