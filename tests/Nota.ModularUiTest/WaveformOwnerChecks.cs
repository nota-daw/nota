// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A warp or trim drag belongs to the clip it was started on (--clip-shape, #1247 044). The audio
// clip editor reads the clip again while a pointer is down: an undo runs, an agent edits the clip,
// Warp is switched. A handle that no longer stands for what was pressed must not write anything.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Engine;
using Ui = EnvelopeEditingChecks;

internal static class WaveformOwnerChecks
{
    private const double Frames = 96000;   // two seconds at 48 kHz: four beats at 120 BPM

    private static readonly (double[] Src, double[] Beat) Four = ([0, 24000, 60000, Frames], [0, 1, 2.5, 4]);
    private static readonly (double[] Src, double[] Beat) Moved = ([0, 30000, 66000, Frames], [0, 1.25, 2.75, 4]);
    private static readonly (double[] Src, double[] Beat) Ends = ([0, Frames], [0, 4]);

    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        string wav = Path.Combine(Path.GetTempPath(), "nota-wave-" + Guid.NewGuid().ToString("N") + ".wav");
        Ui.WriteTone(wav);
        try
        {
            Aligned(Check, pump, wav);
            Replaced(Check, pump, wav);
            Dropped(Check, pump, wav);
            TempoField(Check, pump, wav);
            Exported(Check, pump, wav);
        }
        finally { ClipToolPrefs.State.SetPrimary(EditTool.Select); File.Delete(wav); }
        return ran;
    }

    // The handles stay on the source they were set on, and Undo brings the bounds back.
    private static void Aligned(Action<bool, string> check, Action pump, string wav)
    {
        foreach (bool reversed in new[] { false, true })
        {
            using var r = new Rig(wav, pump, warped: true, reversed);
            r.Press(r.X(0));
            r.Drag(r.X(1));
            check(r.Shown == (1, 4), $"a trim drag previews the bounds, reversed {reversed} ({r})");
            r.Release(r.X(1));
            check(r.Trim == (1, 4) && r.Shown == (1, 4) && r.Markers == Text(Four), $"a trim keeps the warp under it, reversed {reversed} ({r})");
            r.Undo();
            check(r.Trim == (0, 4) && r.Shown == (0, 4), $"Undo restores the bounds, reversed {reversed} ({r})");
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            r.Press(r.X(2.5));
            r.Drag(r.X(3));
            r.Release(r.X(3));
            check(r.Markers == Text((Four.Src, [0, 1, 3, 4])), $"a marker drag keeps its source and moves its beat ({r})");
            r.Undo();
            check(r.Markers == Text(Four), $"Undo restores the markers ({r})");
        }
        using (var r = new Rig(wav, pump, warped: false))
        {
            r.Press(r.X(Frames));
            r.Drag(r.X(48000));
            r.Release(r.X(48000));
            check(Math.Abs(r.Region.Length - 48000) < 400 && r.Region.Offset == 0, $"an end bracket sets the source region ({r})");
            r.Undo();
            check(r.Region == (0, 0) && r.Shown == (0, 4), $"Undo restores the region ({r})");
        }
        // The start bracket of an unwarped clip moves the played part and keeps its length.
        using (var r = new Rig(wav, pump, warped: false))
        {
            r.Edit(c => c.SetSourceRegion(r.Clip, 12000, 24000));
            r.Press(r.X(12000));
            r.Drag(r.X(20000));
            r.Release(r.X(20000));
            check(Math.Abs(r.Region.Offset - 20000) < 400 && r.Region.Length == 24000, $"a start bracket moves the region ({r})");
        }
        // The same clip read again (its gain changed) does not end a drag.
        foreach (double from in new[] { 0.0, 2.5 })
        {
            using var r = new Rig(wav, pump, warped: true);
            r.Press(r.X(from));
            r.Drag(r.X(from + 0.25));
            r.Edit(c => c.SetGain(r.Clip, 0.5f));
            string kept = r.Preview;
            r.Release(r.X(from + 0.25));
            check(r.Thrown is null && (from == 0 ? r.Trim == (0.25, 4) : r.Markers == Text((Four.Src, [0, 1, 2.75, 4]))),
                $"a gain change during a drag from beat {from} keeps the drag ({kept}; {r})");
        }
    }

    // The clip changes under the pointer: the pressed handle is gone or stands for something else.
    private static void Replaced(Action<bool, string> check, Action pump, string wav)
    {
        foreach (var (name, now) in new[] { ("fewer", Ends), ("other", Moved) })
        {
            using var r = new Rig(wav, pump, warped: true);
            r.Press(r.X(2.5));
            r.Drag(r.X(2.75));
            r.Edit(c => c.SetWarpMarkers(r.Clip, now.Src, now.Beat));
            r.Drag(r.X(3.25));
            r.Release(r.X(3.25));
            check(r.Thrown is null && r.Commits == 0 && r.Markers == Text(now), $"a marker drag writes nothing over {name} markers ({r})");
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            ClipToolPrefs.State.SetPrimary(EditTool.Erase);
            r.Press(r.X(1));
            r.Edit(c => c.SetWarpMarkers(r.Clip, Moved.Src, Moved.Beat));
            r.Drag(r.X(2.75));
            r.Release(r.X(2.75));
            check(r.Thrown is null && r.Commits == 0 && r.Markers == Text(Moved), $"an Erase drag takes no marker that came later ({r})");
            ClipToolPrefs.State.SetPrimary(EditTool.Select);
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            r.ScrubTempo(40);
            r.Edit(c => c.SetWarpMarkers(r.Clip, Moved.Src, Moved.Beat));
            r.ScrubMore(60);
            check(r.Thrown is null && r.Commits == 0 && r.Markers == Text(Moved), $"a segment tempo drag does not go on over other markers ({r})");
        }
        // New bounds end a marker edit too: its shorter warp would cut or reset them.
        foreach (string drag in new[] { "marker", "segment tempo", "Erase" })
        {
            using var r = new Rig(wav, pump, warped: true);
            string markers = r.Markers;
            if (drag == "Erase") ClipToolPrefs.State.SetPrimary(EditTool.Erase);
            if (drag == "segment tempo") r.ScrubTempo(40);
            else { r.Press(r.X(1)); r.Drag(r.X(1.25)); }
            r.Edit(c => c.SetWarpTrim(r.Clip, 0.5, 3.75));
            if (drag == "segment tempo") r.ScrubMore(60);
            else { r.Drag(r.X(1.5)); r.Release(r.X(1.5)); }
            check(r.Thrown is null && r.Commits == 0 && r.Markers == markers && r.Trim == (0.5, 3.75), $"a {drag} drag ends when the clip's bounds change ({r})");
            ClipToolPrefs.State.SetPrimary(EditTool.Select);
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            r.Press(r.X(0));
            r.Drag(r.X(1));
            r.Edit(c => c.SetWarpTrim(r.Clip, 0.5, 3));
            r.Drag(r.X(2));
            r.Release(r.X(2));
            check(r.Thrown is null && r.Commits == 0 && r.Trim == (0.5, 3), $"a trim drag does not overwrite bounds set meanwhile ({r})");
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            r.Press(r.X(0));
            r.Drag(r.X(1));
            r.Edit(c => c.SetWarpMarkers(r.Clip, Moved.Src, Moved.Beat));
            r.Drag(r.X(2));
            r.Release(r.X(2));
            check(r.Thrown is null && r.Commits == 0 && r.Trim == (0, 4) && r.Markers == Text(Moved), $"a trim drag ends when the markers under it change ({r})");
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            r.Press(r.X(0));
            r.Drag(r.X(1));
            r.Edit(c => c.SetWarp(r.Clip, false, WarpMode.Beats));
            r.Drag(r.X(48000));
            r.Release(r.X(48000));
            check(r.Thrown is null && r.Commits == 0 && r.Region == (0, 0), $"a trim drag ends when Warp is switched off ({r})");
        }
        using (var r = new Rig(wav, pump, warped: false))
        {
            r.Press(r.X(Frames));
            r.Drag(r.X(72000));
            r.Edit(c => c.SetSourceRegion(r.Clip, 12000, 24000));
            r.Drag(r.X(60000));
            r.Release(r.X(60000));
            check(r.Thrown is null && r.Commits == 0 && r.Region == (12000, 24000), $"a bracket drag does not overwrite a region set meanwhile ({r})");
        }
    }

    // Esc or a lost pointer drops the drag, as it does for a warp marker.
    private static void Dropped(Action<bool, string> check, Action pump, string wav)
    {
        foreach (string drag in new[] { "marker", "trim", "region" })
            foreach (string how in new[] { "Esc", "a lost pointer" })
            {
                using var r = new Rig(wav, pump, warped: drag != "region");
                double from = drag switch { "marker" => 2.5, "trim" => 0, _ => Frames }, to = drag switch { "marker" => 3, "trim" => 1, _ => 48000 };
                string before = r.Preview;
                r.Press(r.X(from));
                r.Drag(r.X(to));
                string during = r.Preview;
                bool took = true;
                if (how == "Esc") took = r.Editor.CancelGesture(); else r.LosePointer();
                pump();
                check(took && during != before && r.Preview == before, $"{how} puts a {drag} drag back ({during} → {r.Preview})");
                r.Hover(r.X(to * 0.9));
                r.Release(r.X(to * 0.9));
                check(r.Thrown is null && r.Commits == 0 && r.Preview == before, $"after {how} the {drag} does not follow the pointer or commit ({r})");
            }
        // macOS: the pointer is lost first, and the button-up follows in the same turn.
        foreach (string drag in new[] { "marker", "trim", "region" })
        {
            using var r = new Rig(wav, pump, warped: drag != "region");
            r.Press(r.X(drag switch { "marker" => 2.5, "trim" => 0, _ => Frames }));
            r.Drag(r.X(drag switch { "marker" => 3, "trim" => 1, _ => 48000 }));
            string during = r.Preview;
            r.LoseThenRelease();
            check(r.Thrown is null && r.Commits == 1 && r.Preview == during, $"a {drag} drag commits when the pointer is lost just before the release ({during}; {r})");
        }
    }

    // The tempo typed for a segment, and the picked marker, belong to the markers they were opened on.
    private static void TempoField(Action<bool, string> check, Action pump, string wav)
    {
        foreach (string how in new[] { "Enter", "Esc", "other markers" })
        {
            using var r = new Rig(wav, pump, warped: true);
            r.OpenTempo("90");
            if (how == "other markers") r.Edit(c => c.SetWarpMarkers(r.Clip, Moved.Src, Moved.Beat));
            r.Key(how == "Esc" ? PhysicalKey.Escape : PhysicalKey.Enter);
            string want = how switch { "Enter" => Text((Four.Src, [0, 0.75, 2.25, 3.75])), "Esc" => Text(Four), _ => Text(Moved) };
            check(r.Thrown is null && r.Markers == want && r.Commits == (how == "Enter" ? 1 : 0), $"a typed segment tempo, then {how} ({r})");
        }
        using (var r = new Rig(wav, pump, warped: true))
        {
            r.Press(r.X(2.5));
            r.Release(r.X(2.5));
            int picked = r.Picked;
            r.Edit(c => c.SetWarpMarkers(r.Clip, [0, 12000, .. Four.Src[1..]], [0, 0.5, .. Four.Beat[1..]]));
            check(picked == 2 && r.Picked == 3, $"the picked marker stays picked when one lands before it ({picked} → {r.Picked})");
            r.Edit(c => c.SetWarpMarkers(r.Clip, Moved.Src, Moved.Beat));
            check(r.Picked == -1, $"a marker that is gone is no longer picked ({r.Picked})");
        }
    }

    // The clip dragged out as a sample is the part its brackets show, the way it plays.
    private static void Exported(Action<bool, string> check, Action pump, string wav)
    {
        foreach (bool reversed in new[] { false, true })
        {
            using var r = new Rig(wav, pump, warped: true, reversed);
            r.Edit(c => c.SetWarpTrim(r.Clip, 1, 3));
            var (got, source) = r.Export();
            var want = source[24000..72000];
            if (reversed) Array.Reverse(want);
            check(r.Thrown is null && got.AsSpan().SequenceEqual(want), $"a trimmed clip exports its played part, reversed {reversed} ({got.Length} frames)");
        }
    }

    private static string Text((double[] Src, double[] Beat) m)
        => string.Join(" ", m.Src.Zip(m.Beat, (s, b) => FormattableString.Invariant($"{s:0}:{b:0.##}")));

    /// <summary>An audio clip of four beats in its editor.</summary>
    private sealed class Rig : IDisposable
    {
        private readonly Engine _engine = new();
        private readonly Track _track;
        private readonly Window _window;
        private readonly Control _wave;
        private readonly Action _pump;
        private readonly bool _warped;
        private IPointer? _pointer;
        private Point _scrub;
        internal readonly int Clip;
        internal readonly AudioClipEditorView Editor;
        internal int Commits;
        internal Exception? Thrown;

        internal Rig(string wav, Action pump, bool warped, bool reversed = false)
        {
            (_pump, _warped) = (pump, warped);
            _engine.Audio.Stop();
            _engine.Transport.SetBpm(120);
            _track = _engine.Tracks.AddAudio();
            Clip = _track.Clips.AddAudio(wav, 0);
            if (warped)
            {
                _track.Clips.AutoWarp(Clip, 120);
                _track.Clips.SetWarpMarkers(Clip, Four.Src, Four.Beat);
                _track.Clips.SetWarpTrim(Clip, 0, 4);
            }
            if (reversed) _track.Clips.SetReverse(Clip, true);
            _engine.History.Clear();
            ClipToolPrefs.State.SetPrimary(EditTool.Select);
            Editor = new AudioClipEditorView(_engine, _track, Clip, NotaPalette.Accent, () => Commits++);
            _window = new Window { Width = 1300, Height = 420, Content = Editor };
            _window.Show();
            pump();
            _window.CaptureRenderedFrame()?.Dispose();   // the tempo chips are placed as they are drawn
            _wave = Ui.Prop<Control>(Editor, "_wave");
            _wave.AddHandler(InputElement.PointerPressedEvent, (_, e) => _pointer = e.Pointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        internal double X(double at) => (double)Ui.Invoke(_wave, _warped ? "BeatToX" : "SrcToX", at, _wave.Bounds.Width)!;

        private Point At(double x, double? y = null) => _wave.TranslatePoint(new Point(Math.Clamp(x, 1, _wave.Bounds.Width - 1), y ?? _wave.Bounds.Height * 0.6), _window)!.Value;

        private void Try(Action act)
        {
            try { act(); _pump(); }
            catch (Exception ex) { Thrown ??= ex.InnerException ?? ex; }
        }

        internal void Press(double x) => Try(() => _window.MouseDown(At(x), MouseButton.Left));
        internal void Drag(double x) => Try(() => _window.MouseMove(At(x), RawInputModifiers.LeftMouseButton));
        internal void Hover(double x) => Try(() => _window.MouseMove(At(x)));
        internal void Release(double x) => Try(() => _window.MouseUp(At(x), MouseButton.Left));
        internal void LosePointer() => Try(() => _pointer!.Capture(null));
        internal void LoseThenRelease() => Try(() =>
        {
            _pointer!.Capture(null);
            _wave.RaiseEvent(new PointerReleasedEventArgs(_wave, _pointer, _window, default, 0, new PointerPointProperties(), KeyModifiers.None, MouseButton.Left));
        });

        internal void ScrubTempo(double up)
        {
            var hot = (System.Collections.IList)Ui.Prop<object>(_wave, "_bpmHot");
            if (hot.Count == 0) { Thrown = new InvalidOperationException("no tempo chip drawn"); return; }
            var rect = (((Rect rect, int seg, double bpm))hot[0]!).rect;
            _scrub = rect.Center;
            Try(() => _window.MouseDown(At(_scrub.X, _scrub.Y), MouseButton.Left));
            Try(() => _window.MouseMove(At(_scrub.X, _scrub.Y - up), RawInputModifiers.LeftMouseButton));
        }

        internal void ScrubMore(double up)
        {
            Try(() => _window.MouseMove(At(_scrub.X, _scrub.Y - up), RawInputModifiers.LeftMouseButton));
            Try(() => _window.MouseUp(At(_scrub.X, _scrub.Y - up), MouseButton.Left));
        }

        /// <summary>An edit made elsewhere, and the refresh it brings.</summary>
        internal void Edit(Action<ClipCollection> edit) => Try(() => { edit(_track.Clips); Editor.Reload(); });

        internal void OpenTempo(string text) => Try(() =>
        {
            Ui.Invoke(Editor, "ShowBpmEditor", 0, 120.0, 200.0, 26.0);
            _pump();
            Ui.Prop<TextBox>(Editor, "_bpmBox").Text = text;
        });
        internal void Key(PhysicalKey key) => Try(() => _window.KeyPressQwerty(key, RawInputModifiers.None));
        internal int Picked => Ui.Prop<int>(_wave, "_selMk");

        internal (float[] Written, float[] Source) Export()
        {
            var item = ClipAudioExport.AsSample(_engine.Audio, _track.Clips, Clip, "wave")!;
            byte[] file = File.ReadAllBytes(item.Path);
            Directory.Delete(Path.GetDirectoryName(item.Path)!, recursive: true);
            int data = file.AsSpan().IndexOf("data"u8);
            var written = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(file.AsSpan(data + 8, BitConverter.ToInt32(file, data + 4))).ToArray();
            return (written, _engine.Audio.ReadSample(Info.SampleId));
        }

        internal void Undo() => Try(() => { _engine.History.Undo(); Editor.Reload(); });

        private AudioClipInfo Info => _track.Clips.TryGetAudioClipInfo(Clip, out var info) ? info : default;
        internal (double, double) Trim => (Math.Round(Info.WarpPlayStart, 3), Math.Round(Info.WarpPlayEnd, 3));
        internal (double Offset, long Length) Region => (Math.Round(Info.SourceOffsetFrames), Info.LengthFrames);
        internal string Markers => Text(_track.Clips.GetWarpMarkers(Clip));
        /// <summary>The played part the view shows, in beats.</summary>
        internal (double, double) Shown
        {
            get
            {
                var (from, to) = ((double, double))Ui.Invoke(_wave, "Played")!;
                if (Info.Reversed) (from, to) = (1 - to, 1 - from);
                return (Math.Round(from * 4, 2), Math.Round(to * 4, 2));
            }
        }
        /// <summary>What the view shows: the played part and the markers' beats.</summary>
        internal string Preview => FormattableString.Invariant($"{Shown} ") + string.Join(" ",
            Ui.Prop<WarpMarkers>(_wave, "_markers").Live.Select(m => FormattableString.Invariant($"{m.Beat:0.##}")));

        public override string ToString() => $"{Commits} commits; trim {Trim}; region {Region}; {Markers}" + (Thrown is null ? "" : $"; {Thrown.GetType().Name}: {Thrown.Message}");

        public void Dispose() { _window.Close(); _pump(); _engine.Dispose(); }
    }
}
