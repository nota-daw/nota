// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Nota.App;
using Nota.Engine;

/// <summary>The EQs' graphs: a band's node is where the curve says it is at every size and scale, a drag past
/// the graph stops at the band's limits, and a drag ends once and Esc takes all of it back.</summary>
internal static class CurveChecks
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const int Freq = 2, Gain = 3, Q = 4;

    public static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        foreach (var (name, kind, perBand) in new[] { ("EQ-8", Eq8Kind, Eq8.PerBand), ("Dynamic EQ", DynamicEqKind, DynEq.PerBand) })
        {
            OnTheCurve(name, kind, perBand, check, pump);
            Limits(name, kind, perBand, check, pump);
            Together(name, kind, perBand, check, pump);
            Cancelled(name, kind, perBand, check, pump);
            OtherButton(name, kind, perBand, check, pump);
        }
        Range(check, pump);
        Instrument(check, pump);
        Reduction(check, pump, shots);
    }

    private const int Eq8Kind = 0, DynamicEqKind = 13;

    /// <summary>What a device card on this track is given.</summary>
    public static DeviceCardContext Card(Engine engine, Track track) => new(track.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
        () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
        targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History, midi: engine.Midi);

    private sealed class Rig : IDisposable
    {
        public readonly Engine Engine = new();
        public readonly EffectCardEditing Edit;
        public readonly Control Curve;
        public readonly Window Window;
        private readonly int _perBand;
        private readonly Action _pump;

        public Rig(int kind, int perBand, Action pump, double width = 420, double height = 200)
        {
            (_perBand, _pump) = (perBand, pump);
            Engine.Audio.Stop();
            var track = Engine.Tracks.AddInstrument();
            track.Devices.AddAudioEffect(kind)!.TryGetIndex(out int index);
            Edit = new EffectCardEditing(Card(Engine, track), index, null, null);
            Curve = kind == Eq8Kind ? new Eq8Curve(Edit) : new DynamicEqCurve(Edit);
            (Curve.Width, Curve.Height) = (width, height);
            (Curve.HorizontalAlignment, Curve.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
            Curve.Margin = new Thickness(40);
            Window = new Window { Width = 1100, Height = 620, Content = new Panel { Children = { Curve } } };
            for (int b = 0; b < 8; b++) Set(b, 0, 0);
            Window.Show();
            pump();
        }

        public double Get(int band, int field) => Edit.Get(band * _perBand + field);
        public void Set(int band, int field, double value) => Edit.Set(band * _perBand + field, (float)value);
        public void Bell(int band, double hz, double gain, double q = 2)
        {
            Set(band, 1, EqMath.Bell); Set(band, Freq, hz); Set(band, Gain, gain); Set(band, Q, q); Set(band, 0, 1);
            _pump();
        }
        public Point Node(int band) => (Point)Curve.GetType().GetMethod("NodeAt", Private)!.Invoke(Curve, [band])!;
        public double PlotHeight => (double)Curve.GetType().GetProperty("PlotH", Private)!.GetValue(Curve)!;
        public string Shown(int band) => $"{Get(band, Freq):0.#} Hz {Get(band, Gain):0.##} dB Q {Get(band, Q):0.###}";

        private Point At(Point p) => Curve.TranslatePoint(p, Window)!.Value;
        public void Press(Point p, RawInputModifiers held = RawInputModifiers.None, MouseButton button = MouseButton.Left) { Window.MouseDown(At(p), button, held); _pump(); }
        public void Move(Point p, RawInputModifiers held = RawInputModifiers.None) { Window.MouseMove(At(p), held | RawInputModifiers.LeftMouseButton); _pump(); }
        public void Release(Point p, MouseButton button = MouseButton.Left) { Window.MouseUp(At(p), button); _pump(); }
        public void Esc() { Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); _pump(); }
        public void Dispose() { Window.Close(); _pump(); Engine.Dispose(); }
    }

    // Case 1: at each size of the graph and each dB scale.
    private static void OnTheCurve(string name, int kind, int perBand, Action<bool, string> check, Action pump)
    {
        int scale = kind == Eq8Kind ? Eq8.GraphRangeP : DynEq.GraphRangeP;
        double worst = 0, off = 0;
        foreach (var (w, h) in new[] { (240.0, 110.0), (420, 200), (980, 520) })
        {
            using var r = new Rig(kind, perBand, pump, w, h);
            for (int range = 0; range < EqMath.GraphRanges.Length; range++)
            {
                double full = EqMath.GraphRangeDb(range);
                r.Edit.Set(scale, range);
                r.Bell(1, range % 2 == 0 ? 300 : 2500, full * 0.4);   // apart, or the next press is a double-click
                var from = r.Node(1);
                var to = from + new Vector(w * 0.11, h * 0.13);
                r.Press(from); r.Move(to); r.Release(to);
                var at = r.Node(1);
                worst = Math.Max(worst, Math.Max(Math.Abs(at.X - to.X), Math.Abs(at.Y - to.Y)));
                // The band's own response at its frequency, drawn by the curve's scale.
                Span<EqMath.Bq> sections = stackalloc EqMath.Bq[EqMath.MaxSections];
                double hz = r.Get(1, Freq);
                int n = EqMath.Cascade(sections, EqMath.Bell, 0, 48000, hz, r.Get(1, Gain), r.Get(1, Q));
                double peak = EqMath.BandMagDb(sections[..n], n, 2 * Math.PI * hz / 48000);
                off = Math.Max(off, Math.Max(Math.Abs(EqMath.GainToN(peak, full) * r.PlotHeight - at.Y), Math.Abs(EqMath.FreqToN(hz) * w - at.X)));
            }
        }
        check(worst < 0.6, $"{name}: a node stays under the pointer at three sizes and five scales (off by {worst:0.##} px)");
        check(off < 0.6, $"{name}: and on its band's curve (off by {off:0.##} px)");
    }

    // Case 2: past the graph on every side, and back.
    private static void Limits(string name, int kind, int perBand, Action<bool, string> check, Action pump)
    {
        using var r = new Rig(kind, perBand, pump);
        r.Bell(1, 1000, 3);
        var from = r.Node(1);
        string was = r.Shown(1);
        r.Press(from);
        r.Move(new(5000, -5000));
        bool high = r.Get(1, Freq) == r.Edit.Maximum(perBand + Freq) && r.Get(1, Gain) == r.Edit.Maximum(perBand + Gain);
        string top = r.Shown(1);
        r.Move(new(-5000, 5000));
        bool low = r.Get(1, Freq) == r.Edit.Minimum(perBand + Freq) && r.Get(1, Gain) == r.Edit.Minimum(perBand + Gain);
        string bottom = r.Shown(1);
        r.Move(from);
        check(high && low, $"{name}: a drag past the graph stops at the band's limits ({top}; {bottom})");
        check(r.Shown(1) == was, $"{name}: and comes back with the pointer ({r.Shown(1)})");
        r.Move(new(from.X, -5000), RawInputModifiers.Control);
        double wide = r.Get(1, Q);
        r.Move(new(from.X, 5000), RawInputModifiers.Control);
        check(wide == r.Edit.Maximum(perBand + Q) && r.Get(1, Q) == r.Edit.Minimum(perBand + Q), $"{name}: so does its Q ({wide:0.###}, {r.Get(1, Q):0.###})");
        r.Release(from);
    }

    // Two picked bands keep their distance, also after one of them met a limit.
    private static void Together(string name, int kind, int perBand, Action<bool, string> check, Action pump)
    {
        using var r = new Rig(kind, perBand, pump);
        r.Bell(1, 200, 2); r.Bell(2, 8000, -4);
        var from = r.Node(1);
        string was = $"{r.Shown(1)}, {r.Shown(2)}";
        r.Press(r.Node(2)); r.Release(r.Node(2));
        Thread.Sleep(600);
        r.Press(from, RawInputModifiers.Shift);
        r.Move(from + new Vector(40, -20));
        double one = r.Node(1).X - from.X, both = EqMath.FreqToN(r.Get(2, Freq)) - EqMath.FreqToN(8000);
        r.Move(from + new Vector(300, 0));
        bool met = r.Get(2, Freq) == r.Edit.Maximum(2 * perBand + Freq);
        r.Move(from);
        check(Math.Abs(one - 40) < 0.6 && Math.Abs(both * 420 - 40) < 0.6, $"{name}: picked bands move together ({one:0.#}, {both * 420:0.#} px)");
        check(met && $"{r.Shown(1)}, {r.Shown(2)}" == was, $"{name}: and keep their distance after one met a limit ({r.Shown(1)}, {r.Shown(2)})");
        r.Release(from);
        r.Engine.History.Clear();
        Thread.Sleep(600);
        r.Press(from); r.Move(from + new Vector(40, -20)); r.Release(from + new Vector(40, -20));
        string moved = $"{r.Shown(1)}, {r.Shown(2)}";
        r.Engine.History.Undo();
        check(moved != was && $"{r.Shown(1)}, {r.Shown(2)}" == was && !r.Engine.History.CanUndo, $"{name}: one undo step takes them back ({moved} -> {r.Shown(1)}, {r.Shown(2)})");
    }

    private static void Cancelled(string name, int kind, int perBand, Action<bool, string> check, Action pump)
    {
        using var r = new Rig(kind, perBand, pump);
        r.Bell(1, 1000, 3); r.Bell(2, 4000, -3);
        r.Press(r.Node(2)); r.Release(r.Node(2));
        string was = $"{r.Shown(1)}, {r.Shown(2)}";
        r.Engine.History.Clear();
        Thread.Sleep(600);
        var from = r.Node(1);
        r.Press(from, RawInputModifiers.Shift);
        r.Move(from + new Vector(60, -30));
        r.Move(from + new Vector(60, -60), RawInputModifiers.Control);
        string during = $"{r.Shown(1)}, {r.Shown(2)}";
        r.Esc();
        string after = $"{r.Shown(1)}, {r.Shown(2)}";
        check(during != was && after == was, $"{name}: Esc puts every band back ({was} -> {during} -> {after})");
        r.Move(from + new Vector(90, 0));
        check($"{r.Shown(1)}, {r.Shown(2)}" == was, $"{name}: the pointer, still down, moves nothing more");
        r.Release(from);
        r.Engine.History.Undo();
        check($"{r.Shown(1)}, {r.Shown(2)}" == was, $"{name}: and Undo has nothing of it to take back ({r.Shown(1)}, {r.Shown(2)})");
    }

    // A second button during a drag opened an undo step that nothing closed.
    private static void OtherButton(string name, int kind, int perBand, Action<bool, string> check, Action pump)
    {
        foreach (var button in new[] { MouseButton.Middle, MouseButton.Right })
        {
            using var r = new Rig(kind, perBand, pump);
            r.Bell(1, 1000, 3);
            var from = r.Node(1);
            r.Press(from); r.Move(from + new Vector(20, 0));
            r.Press(from + new Vector(20, 0), RawInputModifiers.LeftMouseButton, button);
            r.Release(from + new Vector(20, 0), button);
            r.Release(from + new Vector(20, 0));
            r.Esc();   // a menu it may have opened
            var tracks = r.Engine.Tracks;
            r.Engine.History.Clear();
            int had = tracks.Count;
            tracks.AddInstrument(); tracks.AddInstrument();
            r.Engine.History.Undo();
            check(tracks.Count == had + 1, $"{name}: after the {button} button during a drag, edits are undone one by one ({had + 2} -> {tracks.Count} tracks)");
        }
    }

    // The Dynamic EQ's own handle: how far a band moves by itself.
    private static void Range(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(DynamicEqKind, DynEq.PerBand, pump);
        r.Bell(1, 1000, 6);
        r.Set(1, DynEq.ModeF, DynEq.Duck);
        r.Set(1, DynEq.RangeF, -6);
        pump();
        double At(double db) => EqMath.GainToN(db, EqMath.GraphRangeDb((int)r.Edit.Get(DynEq.GraphRangeP))) * r.PlotHeight;
        var from = new Point(r.Node(1).X, At(0));   // where the band goes at most
        double Now() => r.Get(1, DynEq.RangeF);
        r.Press(from);
        r.Move(from + new Vector(0, 30));
        double during = Now(), to = At(6 + during);
        r.Esc();
        check(Math.Abs(to - from.Y - 30) < 0.6 && Now() == -6, $"Dynamic EQ: a band's range follows the pointer and Esc puts it back ({during:0.##} dB -> {Now():0.##})");
        r.Release(from);
        Thread.Sleep(600);
        r.Press(from); r.Move(new(from.X, 5000));
        double far = Now();
        r.Move(from); r.Release(from);
        check(far == r.Edit.Minimum(DynEq.PerBand + DynEq.RangeF) && Now() == -6, $"Dynamic EQ: it stops at its limit and comes back ({far:0.##}, {Now():0.##})");
    }

    // The filter graph of the instruments sets two parameters at once.
    private static void Instrument(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var edit = new InstrumentCardEditing(Card(engine, engine.Tracks.AddInstrument()), null);
        (int, string) Param(string part)
        {
            int i = Enumerable.Range(0, edit.Count).First(p => edit.Id(p).Contains(part, StringComparison.OrdinalIgnoreCase));
            return (i, edit.Id(i));
        }
        var (cutoff, resonance) = (Param("cut"), Param("res"));
        edit.Set(cutoff.Item1, 0.4f);
        edit.Set(resonance.Item1, 0.3f);
        var graph = new VoltFilter(edit) { Width = 300, Height = 120, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        graph.Target("FILTER", cutoff, resonance, 0);
        var window = new Window { Width = 400, Height = 200, Content = graph };
        window.Show();
        pump();
        string Now() => $"{edit.Get(cutoff.Item1):0.###}, {edit.Get(resonance.Item1):0.###}";
        string was = Now();
        engine.History.Clear();
        window.MouseDown(new(150, 60), MouseButton.Left); pump();
        window.MouseMove(new(5000, -5000), RawInputModifiers.LeftMouseButton); pump();
        string far = Now();
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); pump();
        window.MouseMove(new(60, 60), RawInputModifiers.LeftMouseButton); pump();
        string after = Now();
        window.MouseUp(new(60, 60), MouseButton.Left); pump();
        check(far == "1, 1" && after == was, $"an instrument's filter: a drag past the graph stops at the limits and Esc takes it back ({was} -> {far} -> {after})");
        window.Close();
        pump();
    }

    // The compressor's four seconds are four seconds.
    private static void Reduction(Action<bool, string> check, Action pump, string? shots)
    {
        double now = 100;
        var view = new CompGrHistoryView { Width = 324, Height = 120, Margin = new Thickness(20) };
        var clock = typeof(CompGrHistoryView).GetProperty("Now", Private);
        clock?.SetValue(view, (Func<double>)(() => now));
        var window = new Window { Width = 380, Height = 160, Content = view, Background = NotaPalette.BgSunken };
        window.Show();
        pump();
        void Feed(double seconds, double db) { for (double end = now + seconds; now < end; now += 0.033) view.Push(db + Math.Sin(now * 3)); }
        double Left()
        {
            window.CaptureRenderedFrame()?.Dispose();
            using var frame = window.CaptureRenderedFrame()!;
            using var pixels = frame.Lock();
            for (int x = 24; x < 340; x++)
                for (int y = 38; y < 120; y++)
                    if (Marshal.ReadByte(pixels.Address, y * pixels.RowBytes + x * 4 + 1) > 190) return (x - 23) / 318.0;
            return 1;
        }
        Feed(4.2, 5);
        double full = Left();
        if (shots is not null) window.CaptureRenderedFrame()!.Save(Path.Combine(Directory.CreateDirectory(shots).FullName, "reduction.png"));
        check(full < 0.1, $"four seconds of reduction fill a graph marked −4 s to now (from {full:0.00})");
        now += 60;
        Feed(1, 2);
        check(view.Peak < 4 && Left() > 0.6, $"shown again after a minute, it holds the second since (peak {view.Peak:0.0} dB, from {Left():0.00})");
        window.Close();
        pump();
    }
}
