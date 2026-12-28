// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The wave of an audio clip as it sounds, its ADSR in the envelope list, and the title band of a
// clip on the arrangement (specs/148). Alone: `-- --clip-shape`.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;
using Nota.Engine;
using Mouse = EnvelopeEditingChecks.Mouse;
using Ui = EnvelopeEditingChecks;

internal static class ClipShapeChecks
{
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, "#148 " + label); }
        string wav = Path.Combine(Path.GetTempPath(), "nota-shape-" + Guid.NewGuid().ToString("N") + ".wav");
        Ui.WriteTone(wav);
        try
        {
            Waves(Check, pump, wav);
            Played(Check, pump, wav);
            Loops(Check, pump, wav);
            WriteHits(wav);
            List(Check, pump, wav);
            Bands(Check, pump, wav);
            Speed(Check, pump, wav);
        }
        finally { File.Delete(wav); }
        return ran;
    }

    // An audio clip in its editor and on the arrangement, wired as in the main window.
    private sealed class Pair : IDisposable
    {
        public readonly Engine Engine = new();
        public readonly Track Track;
        public readonly int Clip;
        public readonly ArrangementView View;
        public readonly AudioClipEditorView Editor;
        public readonly Window Window;
        public readonly Control Wave, Lanes;
        private readonly Action _pump;

        public Pair(string wav, Action pump, Action<Pair>? setUp = null)
        {
            _pump = pump;
            Engine.Audio.Stop();
            Engine.Transport.SetBpm(120);
            Track = Engine.Tracks.AddAudio();
            Clip = Track.Clips.AddAudio(wav, 0);
            Track.Clips.SetGain(Clip, 2);
            setUp?.Invoke(this);
            ClipToolPrefs.State.SetPrimary(EditTool.Select);
            View = new ArrangementView(Engine);
            Editor = new AudioClipEditorView(Engine, Track, Clip, NotaPalette.Accent, () => View.Refresh())
            { ShapeShown = (volume, adsr) => ClipEditorLink.ShowShape(View, Track.Id, Clip, volume, adsr) };
            Window = new Window { Width = 1300, Height = 800, Content = new Grid { RowDefinitions = new("*,*"), Children = { View, Editor } } };
            Grid.SetRow(Editor, 1);
            Window.Show();
            pump();
            while (X(4) - X(0) < 400) { View.ZoomAtBeat(1.3, 0); pump(); }
            Wave = Ui.Prop<Control>(Editor, "_wave");
            Lanes = Ui.Prop<Control>(View, "_lanes");
        }

        public ClipEnvelopeEditor Envelope => Ui.Prop<ClipEnvelopeEditor>(Wave, "Envelope");
        public ArrangementView.ClipVM Vm => View.Tracks[0].Clips.Find(c => c.ClipIndex == Clip)!;
        public double X(double beat) => (double)Ui.Invoke(View, "BeatToX", beat)!;
        public AdsrFrame Lane => (AdsrFrame)Ui.Invoke(Lanes, "AdsrFrameOf", Vm, 0)!;
        public void Tab(int tab) => Ui.Tab(Window, Editor, tab, _pump);
        public void Reload() { Editor.Reload(); View.Refresh(); _pump(); }

        public SkiaSharp.SKBitmap Capture()
        {
            Window.UpdateLayout();
            using var frame = Window.CaptureRenderedFrame()!;
            using var stream = new MemoryStream();
            frame.Save(stream);
            return SkiaSharp.SKBitmap.Decode(stream.ToArray());
        }

        // How many pixels of a column the wave covers; the pale outline does not count.
        private int Tall(Control on, double x, double top, double bottom, Func<SkiaSharp.SKColor, bool> isWave)
        {
            using var frame = Capture();
            var at = on.TranslatePoint(new Point(x, 0), Window)!.Value;
            int most = 0;
            // A tone has nodes between the pixels: the tallest of a few columns.
            for (int dx = -2; dx <= 2; dx++)
            {
                int rows = 0;
                for (int y = (int)(at.Y + top); y < (int)(at.Y + bottom); y++) if (isWave(frame.GetPixel((int)at.X + dx, y))) rows++;
                most = Math.Max(most, rows);
            }
            return most;
        }

        private static int Tint(SkiaSharp.SKColor c) => Math.Max(c.Red, Math.Max(c.Green, c.Blue)) - Math.Min(c.Red, Math.Min(c.Green, c.Blue));
        public int EditorHeight(double beat) => Tall(Wave, Ui.Frame(Wave).X(beat), 50, Wave.Bounds.Height, c => Tint(c) > 62);
        public int LaneHeight(double beat)
        {
            var ink = ((SolidColorBrush)ArrangementView.TrackBrush(View.Tracks[0].ColorIndex)).Color;
            bool Is(SkiaSharp.SKColor c) => Math.Abs(c.Red - ink.R) + Math.Abs(c.Green - ink.G) + Math.Abs(c.Blue - ink.B) < 150;
            return Tall(Lanes, X(beat), Lane.Top, Lane.Bottom, Is);
        }

        public void Dispose() { Window.Close(); Engine.Dispose(); }
    }

    private static bool About(double a, double b, double by) => Math.Abs(a - b) <= by;

    // ---- the wave follows Volume and the ADSR ----
    private static void Waves(Action<bool, string> check, Action pump, string wav)
    {
        using var p = new Pair(wav, pump);
        int full = p.EditorHeight(1), laneFull = p.LaneHeight(1);
        check(full > 20 && laneFull > 6 && About(p.EditorHeight(3), full, 2) && About(p.LaneHeight(3), laneFull, 2), $"a plain clip is as tall everywhere ({full}, {laneFull})");

        p.Track.Clips.SetVolumeEnvelope(p.Clip, [new(0, 1), new(1.5, 1), new(1.6, 0.5f), new(2.5, 0.5f), new(2.6, 0), new(4, 0)]);
        p.Reload();
        check(About(p.EditorHeight(1), full, 2) && About(p.EditorHeight(2), full / 2.0, 4) && p.EditorHeight(3.3) <= 3,
            $"Sample tab: full, half and silent ({p.EditorHeight(1)}, {p.EditorHeight(2)}, {p.EditorHeight(3.3)})");
        check(About(p.LaneHeight(1), laneFull, 2) && About(p.LaneHeight(2), laneFull / 2.0, 3) && p.LaneHeight(3.3) <= 3,
            $"arrangement: full, half and silent ({p.LaneHeight(1)}, {p.LaneHeight(2)}, {p.LaneHeight(3.3)})");
        Ui.Shot(p.Window, "148-volume-sample.png");
        p.Tab(1);
        Ui.Shot(p.Window, "148-volume.png");

        // A drag of a point, live and dropped.
        p.Track.Clips.SetVolumeEnvelope(p.Clip, [new(0, 1), new(2, 1), new(4, 1)]);
        p.Reload();
        p.Engine.History.Clear();
        int before = p.EditorHeight(1.8), laneBefore = p.LaneHeight(1.8);
        var mouse = new Mouse(p.Window, p.Wave, pump);
        Point At(double beat, float value) => Ui.Frame(p.Wave).At(new(beat, value));
        mouse.Down(At(2, 1));
        mouse.Drag(At(2, 0.5f));
        mouse.Drag(At(2, 0.1f));
        int during = p.EditorHeight(1.8), laneDuring = p.LaneHeight(1.8);
        Ui.Shot(p.Window, "148-drag.png");
        check(during < before * 0.5 && laneDuring < laneBefore * 0.6, $"both waves follow a held point ({before} to {during}, {laneBefore} to {laneDuring})");
        p.Editor.CancelGesture();
        pump();
        check(About(p.EditorHeight(1.8), before, 2) && About(p.LaneHeight(1.8), laneBefore, 1), "Esc brings both waves back");
        mouse.Up(At(2, 0.1f));

        mouse.Down(At(2, 1));
        mouse.Drag(At(2, 0.5f));
        mouse.Drag(At(2, 0.1f));
        mouse.Up(At(2, 0.1f));
        check(p.LaneHeight(1.8) < laneBefore * 0.6 && p.Vm.Volume[1].Value < 0.2, "the release keeps it");
        check(p.Engine.History.Undo() && !p.Engine.History.CanUndo, "one undo step");
        p.Reload();
        check(About(p.EditorHeight(1.8), before, 2) && About(p.LaneHeight(1.8), laneBefore, 1), "an undo shows in both");

        // Pan is not loudness.
        p.Envelope.Pick(1);
        p.Track.Clips.SetPanEnvelope(p.Clip, [new(0, -1), new(4, 1)]);
        p.Reload();
        check(About(p.EditorHeight(1), before, 6) && About(p.LaneHeight(1), laneBefore, 1), $"Pan leaves the wave ({p.EditorHeight(1)} of {before}, {p.LaneHeight(1)} of {laneBefore})");

        // The ADSR, by a handle and by a curve cell, before it is written.
        p.Envelope.Pick(0);
        p.Track.Clips.SetVolumeEnvelope(p.Clip, [new(0, 0.5f)]);
        p.Track.Clips.SetAdsr(p.Clip, new(1, 0, 0, 1));
        p.Reload();
        Ui.Invoke(p.Editor, "SetMode", 2);
        pump();
        AdsrFrame Frame() => (AdsrFrame)Ui.Invoke(p.Wave, "AdsrFrameNow", p.Wave.Bounds.Width, p.Wave.Bounds.Height)!;
        int half = p.EditorHeight(3);
        check(About(half, full / 2.0, 4) && About(p.EditorHeight(0.5), half / 2.0, 4), $"ADSR and Volume multiply ({half}, {p.EditorHeight(0.5)})");
        mouse.Down(new(Frame().X(1), Frame().Y(1)));
        mouse.Drag(new(Frame().X(2), Frame().Y(1)));
        mouse.Drag(new(Frame().X(3), Frame().Y(1)));
        check(p.Track.Clips.GetAdsr(p.Clip).AttackBeats == 1 && About(p.Vm.Adsr.AttackBeats, 3, 0.1), "a held ADSR handle shows on the arrangement before it is written");
        p.Editor.CancelGesture();
        pump();
        check(p.Vm.Adsr.AttackBeats == 1, "Esc takes it back there too");
        mouse.Up(new(Frame().X(3), Frame().Y(1)));
        var cell = p.Editor.GetVisualDescendants().OfType<CurveCell>().First();
        var onCell = new Mouse(p.Window, cell, pump);
        onCell.Down(new(20, 10));
        onCell.Drag(new(20, -25));
        bool bends = p.Vm.Adsr.AttackCurve > 0 && p.Track.Clips.GetAdsr(p.Clip).AttackCurve == 0;
        p.Editor.CancelGesture();
        pump();
        check(bends && p.Vm.Adsr.AttackCurve == 0, "a curve cell shows there while it is held, and goes back");
        onCell.Up(new(20, -25));
    }

    // ---- the envelope lies over what plays ----
    private static void Played(Action<bool, string> check, Action pump, string wav)
    {
        foreach (string how in new[] { "trimmed", "warped", "reversed" })
        {
            using var p = new Pair(wav, pump, q =>
            {
                if (how == "warped")
                {
                    q.Track.Clips.SetWarpMarkers(q.Clip, [0, 96000], [0, 4]);
                    q.Track.Clips.SetWarp(q.Clip, true, WarpMode.RePitch);
                    q.Track.Clips.SetWarpTrim(q.Clip, 1, 3);
                }
                else q.Track.Clips.SetSourceRegion(q.Clip, 24000, 48000);
                if (how == "reversed") q.Track.Clips.SetReverse(q.Clip, true);
            });
            double w = p.Wave.Bounds.Width;
            var frame = Ui.Frame(p.Wave);
            check(About(frame.ClipBeats, 2, 0.01) && About(frame.X(0), w / 4, 1.5) && About(frame.X(2), w * 3 / 4, 1.5),
                $"{how}: the envelope spans the played part ({frame.X(0):F0} – {frame.X(2):F0} of {w:F0})");
            p.Track.Clips.SetVolumeEnvelope(p.Clip, [new(0, 1), new(0.9, 1), new(1, 0), new(2, 0)]);
            p.Reload();
            check(p.EditorHeight(0.5) > 20 && p.EditorHeight(1.5) <= 3, $"{how}: the second half is silent on screen ({p.EditorHeight(0.5)}, {p.EditorHeight(1.5)})");
            Ui.Shot(p.Window, $"148-{how}.png");
            p.Tab(1);
            frame = Ui.Frame(p.Wave);
            check(About(frame.X(0), 0, 1.5) && About(frame.X(2), w, 1.5), $"{how}: Envelope opens with the played part across ({frame.X(0):F0} – {frame.X(2):F0})");
            check(p.EditorHeight(0.5) > 20 && p.EditorHeight(1.5) <= 3 && p.LaneHeight(0.5) > 6 && p.LaneHeight(1.5) <= 3, $"{how}: and shows the same there and on the arrangement");
            p.Tab(0);
            check(About(Ui.Frame(p.Wave).X(0), w / 4, 1.5), $"{how}: Sample gets its view back");
        }
    }

    // ---- loops ----
    private static void Loops(Action<bool, string> check, Action pump, string wav)
    {
        using var p = new Pair(wav, pump, q =>
        {
            q.Track.Clips.SetVolumeEnvelope(q.Clip, [new(0, 1), new(1.9, 1), new(2, 0), new(4, 0)]);
            q.Track.Clips.SetArrangementLoop(q.Clip, 0, 4, 0, 12, checkpoint: true);
        });
        int loud = p.LaneHeight(1);
        check(loud > 6 && About(p.LaneHeight(5), loud, 2) && About(p.LaneHeight(9), loud, 2) && p.LaneHeight(3) <= 3 && p.LaneHeight(7) <= 3 && p.LaneHeight(11) <= 3,
            $"Volume repeats with every pass ({p.LaneHeight(1)}, {p.LaneHeight(3)}, {p.LaneHeight(5)}, {p.LaneHeight(7)})");
        var frame = Ui.Frame(p.Wave);
        check(About(frame.ClipBeats, 4, 0.01) && p.EditorHeight(1) > 20 && p.EditorHeight(3) <= 3, $"the editor shows one pass ({frame.ClipBeats:F2} beats)");
        p.Editor.OnPlayhead(5, true);
        check(About(Ui.Prop<double>(p.Wave, "_frac"), 0.25, 0.001), "the playhead starts over with each pass");
        int loudInEditor = p.EditorHeight(1.5);
        p.Track.Clips.SetAdsr(p.Clip, new(12, 0, 0, 1));
        p.Reload();
        int first = p.LaneHeight(1), last = p.LaneHeight(9);
        check(first < last * 0.4, $"the ADSR runs over the whole clip ({first}, {last})");
        Ui.Shot(p.Window, "148-loop.png");
        int early = p.EditorHeight(0.5), late = p.EditorHeight(1.5);
        check(early < late && late < loudInEditor * 0.25, $"and the pass in the editor is as loud as the first one ({early}, {late} of {loudInEditor})");

        // An offset longer than a pass, as trimming the left edge across one leaves it.
        var far = new ClipMaterial(4, (0, 4, 5));
        check(far.Start == -1 && far.ShareAt(0) == 0.25 && far.ClipBeatAt(0.25, 12) == 0 && far.ClipBeatAt(0.5, 12) == 1 && far.ClipBeatAt(0, 12) == 3,
            $"a clip that starts in a later pass is placed by where in it ({far.Start}, {far.ShareAt(0)}, {far.ClipBeatAt(0.5, 12)})");
        for (double beat = 0; beat < 4; beat += 0.5)
            if (Math.Abs(far.ClipBeatAt(far.ShareAt(beat), 12) - beat) > 1e-9) check(false, $"the playhead and a click agree at beat {beat}");
    }

    // A hit on every eighth note, as a loop looks.
    private static void WriteHits(string path)
    {
        const int rate = 48000, frames = rate * 2;
        var noise = new Random(1);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + frames * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(frames * 2);
        for (int i = 0; i < frames; i++)
            w.Write((short)(16000 * Math.Exp(-(i % 12000) / 3000.0) * (noise.NextDouble() * 2 - 1)));
    }

    // ---- one list ----
    private static void List(Action<bool, string> check, Action pump, string wav)
    {
        using var p = new Pair(wav, pump);
        p.Track.Clips.SetVolumeEnvelope(p.Clip, [new(0, 0.5f), new(4, 1)]);
        p.Reload();
        IEnumerable<string?> Texts() => p.Editor.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
        check(!Texts().Contains("ADSR"), "there is no ADSR tab");
        p.Tab(1);
        var picker = Ui.Prop<StackPanel>(p.Editor, "_envPicker");
        List<MenuItem> Open(int button)
        {
            new Mouse(p.Window, (Control)picker.Children[button], pump).Click(new Point(6, 6));
            return p.Window.GetVisualDescendants().OfType<MenuItem>().Where(i => i.IsEffectivelyVisible).ToList();
        }
        void Pick(MenuItem item)
        {
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            p.Window.KeyPressQwerty(PhysicalKey.Escape, 0);
            pump();
        }
        static string Line(MenuItem i) => i.Header + ": " + MenuKit.GetTrailing(i);
        var items = Open(0);
        Ui.Shot(p.Window, "148-list.png");
        check(items.Select(Line).SequenceEqual([
            Loc.T("common.volume") + ": " + Loc.Plural("clip_envelope.count", 2), Loc.T("common.pan") + ": " + Loc.T("clip_envelope.no_points"), "ADSR: " + Loc.T("clip_envelope.off")]),
            "the list says what is in use: " + string.Join(", ", items.Select(Line)));
        if (items.Count != 3) return;
        Pick(items[2]);
        check(Ui.Prop<int>(p.Editor, "_mode") == 2 && Texts().Count(t => t == "ADSR") >= 2, "ADSR is picked, and its section is called ADSR");
        check(Texts().Contains(Loc.T("common.attack")) && !Texts().Contains(Loc.T("clip_envelope.points")), "its panel comes forward");
        var tools = p.Editor.GetVisualDescendants().OfType<ClipToolPalette>().First();
        check(tools.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Count(b => b.IsEnabled && b.IsEffectivelyVisible) == 1, "only the pointer works there");
        p.Track.Clips.SetAdsr(p.Clip, new(1, 1, 1, 0.4f));
        p.Reload();
        Ui.Shot(p.Window, "148-adsr.png");
        p.Tab(0);
        p.Tab(1);
        check(Ui.Prop<int>(p.Editor, "_mode") == 2, "the Envelope tab comes back to it");

        p.Engine.History.Clear();
        var resets = Open(1);
        Ui.Shot(p.Window, "148-reset.png");
        check(resets.Count == 4 && resets.Count(i => i.IsEnabled) == 3, $"Reset offers Volume, ADSR and all of them ({resets.Count(i => i.IsEnabled)} of {resets.Count})");
        if (resets.Count != 4) return;
        Pick(resets[2]);
        check(p.Track.Clips.GetAdsr(p.Clip).IsIdentity && p.Track.Clips.GetVolumeEnvelope(p.Clip).Length == 2 && p.Engine.History.Undo() && !p.Engine.History.CanUndo, "the ADSR resets alone");
        p.Reload();
        Pick(Open(1)[3]);
        check(p.Track.Clips.GetAdsr(p.Clip).IsIdentity && p.Track.Clips.GetVolumeEnvelope(p.Clip).Length == 0, "Reset all takes the ADSR too");
        check(p.Engine.History.Undo() && !p.Track.Clips.GetAdsr(p.Clip).IsIdentity && p.Track.Clips.GetVolumeEnvelope(p.Clip).Length == 2 && !p.Engine.History.CanUndo, "in one undo step");
        p.Reload();
        Pick(Open(0)[0]);
        check(Ui.Prop<int>(p.Editor, "_mode") == 1 && tools.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Count(b => b.IsEnabled) > 1, "Volume brings the tools back");
        Ui.Shot(p.Window, "148-both.png");
    }

    // ---- the title band ----
    private static void Bands(Action<bool, string> check, Action pump, string wav)
    {
        using var p = new Pair(wav, pump);
        p.Track.Clips.SetAdsr(p.Clip, new(1, 1, 1, 0.4f));
        int midi = p.Engine.Tracks.AddInstrument().Clips.AddMidi(0, 4);
        p.Engine.Tracks.At(1)!.Clips.SetNotes(midi, [new(60, 0, 1, 0.8f), new(64, 1, 1, 0.8f)]);
        p.Reload();
        SkiaSharp.SKColor Pixel(int row, double beat, double down)
        {
            using var frame = p.Capture();
            var at = p.Lanes.TranslatePoint(new Point(p.X(beat), (double)Ui.Invoke(p.Lanes, "RowTop", row)! + down), p.Window)!.Value;
            return frame.GetPixel((int)at.X, (int)at.Y);
        }
        bool Filled(int row, double beat, double down)
        {
            var ink = ((SolidColorBrush)ArrangementView.TrackBrush(p.View.Tracks[row].ColorIndex)).Color;
            var c = Pixel(row, beat, down);
            return Math.Abs(c.Red - ink.R) + Math.Abs(c.Green - ink.G) + Math.Abs(c.Blue - ink.B) < 12;
        }
        check(p.View.ClipStyle == ClipStyle.Tinted, "the default style is Tinted");
        check(Filled(0, 3.5, 8) && Filled(1, 3.5, 8) && !Filled(0, 3.5, 19), "an audio and a MIDI clip have a filled band");
        check(p.Lane.Top - (double)Ui.Invoke(p.Lanes, "RowTop", 0)! >= 17, $"the ADSR starts under it ({p.Lane.Top:F1})");
        var edge = new Point(p.Lane.Right, (double)Ui.Invoke(p.Lanes, "RowTop", 0)! + (double)Ui.Invoke(p.Lanes, "RowH", 0)! / 2);
        check(ClipAdsrKit.Hit(edge, p.Lane, ClipAdsrSettings.Identity) == AdsrHandle.None, "the middle of a clip's edge still trims it");
        foreach (string theme in new[] { "studio-dark", "studio-light", "ember-graphite", "ember-paper" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            pump();
            check(Filled(0, 3.5, 8), $"{theme}: the band is in the track colour");
            double worst = Enumerable.Range(0, 16).Min(i => Contrast(((SolidColorBrush)ArrangementView.TrackBrush(i)).Color, ((SolidColorBrush)NotaPalette.InkOn(ArrangementView.TrackBrush(i))).Color));
            check(worst >= 4.2, $"{theme}: a name reads on every track colour ({worst:F1})");   // the better of the two inks
            Ui.Shot(p.Window, $"148-band-{theme}.png");
        }
        NotaThemeService.Set(new AppearanceChoice(false, "studio-dark", "studio-dark", "studio-dark"));
        // Selected, the outline runs around the band; a row too low for the name keeps a thin one.
        p.View.Select(p.Track.Id, p.Clip);
        pump();
        check(Filled(0, 3.5, 8) && !Filled(0, 3.5, 2.5), "a selected clip keeps its band inside the light outline");
        Ui.Shot(p.Window, "148-band-selected.png");
        p.View.SetTrackHeights([p.Track.Id], 0);   // as low as a row goes
        pump();
        check(Filled(0, 3.5, 4) && !Filled(0, 3.5, 9), "a low row keeps a thin band");
        Ui.Shot(p.Window, "148-band-low.png");
        p.View.SetTrackHeights([p.Track.Id], 90);
        p.View.ClipStyle = ClipStyle.Solid;
        pump();
        Ui.Shot(p.Window, "148-band-solid.png");
        p.View.ClipStyle = ClipStyle.Tinted;
    }

    // A drag redraws both waves with every move, on a full arrangement too.
    private static void Speed(Action<bool, string> check, Action pump, string wav)
    {
        using var p = new Pair(wav, pump, x =>
        {
            for (int row = 0; row < 8; row++)
            {
                var track = row == 0 ? x.Track : x.Engine.Tracks.AddAudio();
                for (int i = row == 0 ? 1 : 0; i < 25; i++) track.Clips.AddAudio(wav, i * 4);
                foreach (var clip in Enumerable.Range(0, 25))
                {
                    track.Clips.SetVolumeEnvelope(clip, [new(0, 0.2f), new(2, 1), new(4, 0.4f)]);
                    track.Clips.SetAdsr(clip, new(1, 1, 1, 0.4f));
                }
            }
        });
        while (p.X(100) > p.Lanes.Bounds.Width) { p.View.ZoomAtBeat(0.7, 0); pump(); }
        using (p.Capture()) { }
        check(p.View.Tracks.Sum(t => t.Clips.Count) == 200, "the arrangement shows 200 clips");
        double Median(Action<int> move)
        {
            var took = new List<double>();
            for (int i = 0; i < 25; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                move(i);
                p.Window.UpdateLayout();
                using (p.Window.CaptureRenderedFrame()) { }
                took.Add(clock.Elapsed.TotalMilliseconds);
            }
            took.Sort();
            return took[12];
        }
        Median(_ => p.Lanes.InvalidateVisual());   // the first ones compile
        double move = Median(i => Ui.Invoke(p.Wave, "ShowAdsr", new ClipAdsrSettings(1 + i / 80.0, 1, 1, 0.4f)));
        foreach (var track in Enumerable.Range(0, 8).Select(i => p.Engine.Tracks.At(i)!))
            for (int i = 0; i < 25; i++) { track.Clips.SetVolumeEnvelope(i, []); track.Clips.SetAdsr(i, ClipAdsrSettings.Identity); }
        p.Reload();
        double plain = Median(_ => p.Lanes.InvalidateVisual()), plainEditor = Median(_ => p.Wave.InvalidateVisual());
        // Against clips without a shape, so the speed of the machine does not decide.
        check(move < 2 * (plain + plainEditor), $"a move among 200 shaped clips draws about as fast as plain ones ({move:F1} ms, plain {plain + plainEditor:F1} ms)");
    }

    private static double Contrast(Color a, Color b)
    {
        static double Light(Color c)
        {
            static double Part(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
