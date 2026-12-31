// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Nota.App;
using Nota.Engine;

/// <summary>Meters and the graphs of a level over time: what they show for the same readings, and after
/// they were hidden for a while.</summary>
internal static class MeterChecks
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        Meters(check, pump);
        Repaints(check, pump);
        History(check, pump, shots);
        Spectrum(check, pump);
        Minimized(check, pump);
    }

    // Case 1: every meter takes the same readings the same way.
    private static void Meters(Action<bool, string> check, Action pump)
    {
        var up = new MeterBar { Height = 100 };
        var along = new MeterBar(horizontal: true) { Width = 100 };
        var fader = new MeterFader(1) { Height = 100 };
        var window = Show(pump, up, along, fader);
        string Read(object meter) => string.Join(" ", new[] { "_levelL", "_levelR", "_holdL", "_holdR" }
            .Select(f => ((double)meter.GetType().GetField(f, Private)!.GetValue(meter)!).ToString("0.###")));
        var seen = new List<string>();
        bool same = true;
        foreach (var (l, r) in new[] { (0.1f, 0.2f), (0.9f, 0.05f), (0f, 0f), (1.4f, 0.5f), (0.3f, 0.3f) })
        {
            var reading = new Nota.Engine.StereoMeter(l, r, 0, 0);
            up.Push(reading); along.Push(reading); fader.Push(reading);
            seen.Add(Read(up));
            same &= Read(along) == Read(up) && Read(fader) == Read(up);
        }
        check(same && seen.Distinct().Count() == 5, $"a strip, a horizontal and a fader's meter agree on five readings: {seen[^1]}");
        check(seen[2].StartsWith("0 0 ") && seen[2].EndsWith(seen[1].Split(' ')[2] + " " + seen[0].Split(' ')[3]), $"silence drops the level at once and keeps the peak ({seen[2]})");
        window.Close();
        pump();
    }

    // Fed at the UI clock with what they already show, they draw nothing.
    private static void Repaints(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var row = new LvMeter { Width = 100 };
        var bar = new MeterBar { Height = 100 };
        var window = Show(pump, row, bar);
        void Feed(double level) { row.Set(0, level, NotaPalette.VizInk, 0.6); bar.Push((float)level, (float)level); }
        Feed(0.5);
        pump();
        check(!Dirty(window, () => Feed(0.5)), "the same reading again draws nothing");
        check(Dirty(window, () => Feed(0.7)), "another one does");
        check(Dirty(window, () => row.Set(0, 0.7, NotaPalette.VizInk, double.NaN)), "so does a marker that goes");
        window.Close();
        pump();
    }

    // Case 2: eight seconds are eight seconds, and a hidden graph does not join what it missed.
    private static void History(Action<bool, string> check, Action pump, string? shots)
    {
        double now = 100;
        var graph = Clocked<LvHistoryView>(() => now);
        (graph.Width, graph.Height) = (324, 120);
        var window = Show(pump, graph);
        window.Height = 160;
        pump();
        void Feed(double seconds, float level)
        {
            for (int i = 0; i < seconds / 0.033; i++) { graph.Push(-120, level, -30); now += 0.033; }
            graph.SetState(true, false, "", "", true);
            pump();
        }
        // Where the output's line is, as shares of the graph's width.
        string Line(float level)
        {
            using var frame = window.CaptureRenderedFrame()!;
            using var pixels = frame.Lock();
            var at = graph.TranslatePoint(new Point(0, 0), window)!.Value;
            double y = at.Y + 1 + -level / 40.0 * (graph.Height - 2);
            var lit = new List<int>();
            for (int x = 6; x < 312; x++)
                if (Enumerable.Range(-1, 3).Any(d => Brightness(pixels, (int)(at.X + x), (int)Math.Round(y) + d) > 120)) lit.Add(x);
            if (lit.Count == 0) return "none";
            var parts = new List<(int A, int B)> { (lit[0], lit[0]) };
            foreach (int x in lit.Skip(1))
                if (x - parts[^1].B <= 3) parts[^1] = (parts[^1].A, x); else parts.Add((x, x));
            return string.Join(" ", parts.Where(p => p.B - p.A > 6).Select(p => $"{Math.Round(p.A / 32.4) / 10:0.0}-{Math.Round(p.B / 32.4) / 10:0.0}"));
        }
        Feed(8, -16);
        string full = Line(-16);
        check(full == "0.0-1.0", $"eight seconds of output fill a graph marked −8 s to now ({full})");
        if (shots is not null) Save("history-full");
        now += 60;
        Feed(2, -16);
        string back = Line(-16);
        check(back is "0.8-1.0" or "0.7-1.0", $"shown again after a minute, it holds the two seconds since ({back})");
        if (shots is not null) Save("history-restored");
        now += 2;
        Feed(1, -16);
        string gap = Line(-16);
        check(gap.Split(' ').Length == 2, $"two seconds hidden are a gap ({gap})");
        window.Close();
        pump();

        void Save(string name)
        {
            Directory.CreateDirectory(shots!);
            using var frame = window.CaptureRenderedFrame()!;
            frame.Save(Path.Combine(shots!, name + ".png"));
        }
    }

    private static void Spectrum(Action<bool, string> check, Action pump)
    {
        double now = 100;
        var graph = Clocked<ReverbToneView>(() => now);
        (graph.Width, graph.Height) = (324, 120);
        var window = Show(pump, graph);
        var scope = new float[SpaceDraw.SpecN];
        void Tail(double level)
        {
            for (int i = 0; i < scope.Length; i++) scope[i] = (float)(level * Math.Sin(i * 0.3));
            graph.Set(2, 0.5, 0.6, 0, false, 20, 20000, false, scope, 0, true, 48000);
        }
        object spectrum = typeof(ReverbToneView).GetField("_spec", Private)!.GetValue(graph)!;
        double Top() => ((double[])spectrum.GetType().GetField("_db", Private)!.GetValue(spectrum)!).Max();
        Tail(1);
        double loud = Top();
        for (int i = 0; i < 30; i++) Tail(0.001);
        double edits = Top();
        check(Math.Abs(edits - loud) < 0.5, $"thirty edits in one moment do not make the tail spectrum fall ({loud:0.0} -> {edits:0.0} dB)");
        for (int i = 0; i < 30; i++) { now += 0.033; Tail(0.001); }
        double second = Top();
        check(Math.Abs(loud - second - 36) < 2, $"a second does, as before ({loud:0.0} -> {second:0.0} dB)");
        Tail(1);
        now += 60;
        Tail(0.001);
        check(Math.Abs(Top() + 60) < 2, $"shown again after a minute, it is the tail's now ({Top():0.0} dB)");
        if (CardStage.Pixels)
        {
            Tail(1);
            CardStage.Frame(window);
            for (int i = 0; i < 40; i++) { now += 0.033; Tail(0); pump(); }
            string? stale = CardStage.Stale(window, pump);
            check(stale is null, $"after a sudden stop the tail's spectrum fades out to the end (stale at {stale})");
        }
        window.Close();
        pump();
    }

    // A device window nobody can see reads nothing.
    private static void Minimized(Action<bool, string> check, Action pump)
    {
        int ticks = 0;
        var window = new DeviceWindow("Device", "Track", "Effect", add =>
        {
            add(() => ticks++);
            return new DeviceWindowPage(new Border { Width = 300, Height = 100 }, 300, 100);
        });
        CardStage.ShowWithoutTips(window);
        pump();
        void Wait()
        {
            ticks = 0;
            using var stop = new CancellationTokenSource(300);
            Dispatcher.UIThread.MainLoop(stop.Token);   // the headless pump runs no timers
        }
        Wait();
        int shown = ticks;
        window.WindowState = WindowState.Minimized;
        pump();
        Wait();
        int hidden = ticks;
        window.WindowState = WindowState.Normal;
        pump();
        Wait();
        check(shown > 0 && hidden == 0 && ticks > 0, $"a device window refreshes its graphs while it is not minimized ({shown}, {hidden}, {ticks} times)");
        window.Close();
        pump();
        Wait();
        check(ticks == 0, $"and never after it closed ({ticks})");
    }

    private static T Clocked<T>(Func<double> clock) where T : Control, new()
    {
        var graph = new T();
        typeof(T).GetProperty("Now", Private)?.SetValue(graph, clock);   // by name: absent before package 055
        return graph;
    }

    private static Window Show(Action pump, params Control[] controls)
    {
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
        foreach (var control in controls) { control.HorizontalAlignment = HorizontalAlignment.Left; panel.Children.Add(control); }
        var window = new Window { Width = 380, Height = 420, Content = panel, Background = NotaPalette.BgSunken };
        CardStage.ShowWithoutTips(window);
        pump();
        return window;
    }

    // Whether the edit asked for a new frame.
    private static bool Dirty(Window window, Action edit)
    {
        bool asked = false;
        void Seen(object? sender, Avalonia.Rendering.SceneInvalidatedEventArgs e) => asked = true;
        using (window.CaptureRenderedFrame()) { }
        var renderer = typeof(TopLevel).GetProperty("Renderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var invalidated = renderer.GetType().GetEvent("SceneInvalidated")!;
        EventHandler<Avalonia.Rendering.SceneInvalidatedEventArgs> seen = Seen;
        invalidated.AddEventHandler(renderer, seen);
        edit();
        using (window.CaptureRenderedFrame()) { }
        invalidated.RemoveEventHandler(renderer, seen);
        return asked;
    }

    private static int Brightness(ILockedFramebuffer pixels, int x, int y)
        => Enumerable.Range(0, 3).Sum(c => Marshal.ReadByte(pixels.Address, y * pixels.RowBytes + x * 4 + c)) / 3;
}
