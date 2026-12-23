// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// BPM in the transport while the master Tempo lane is automated (specs/146): a drag on the field
// takes the tempo over, the marker and the Re-enable chip follow, and the chip gives it back.
// "--tempo-hand [project] [folder]" runs on a project and writes screenshots to the folder.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Engine;
using Nota.Presentation;

internal static class TempoHandChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump, string? project, string? shots)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm, Width = 1500, Height = 900 };
        window.Show();
        pump();
        object? Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        // The app's UI clock does not reliably run in a headless window, so it is stepped here.
        var tick = typeof(MainWindowViewModel).GetMethod("OnTick", Flags)!;
        void Settle(int ms = 400)
        {
            for (var until = DateTime.UtcNow.AddMilliseconds(ms); DateTime.UtcNow < until;)
            {
                engine.RenderOffline(new float[512], 256, 48000);   // stands in for the audio thread
                tick.Invoke(vm, null);
                pump();
                Thread.Sleep(10);
            }
        }
        void Shot(string name)
        {
            if (shots is null) return;
            Settle();
            Directory.CreateDirectory(shots);
            using var frame = window.CaptureRenderedFrame()!;
            frame.Save(Path.Combine(shots, name + ".png"));
        }

        if (project is not null)
        {
            var open = (Task<bool>)Call("OpenProjectAsync", project)!;
            while (!open.IsCompleted) { pump(); Thread.Sleep(10); }
            check(open.Result, "the project opens");
            engine.Audio.Stop();
        }
        else
        {
            int added = engine.MasterTrack.Automation.Add(AutomationTarget.Tempo);
            engine.MasterTrack.Automation.SetPoints(added, [new(0, 80), new(16, 160)]);
        }
        Settle(1500);
        var lanes = engine.MasterTrack.Automation;
        int lane = Enumerable.Range(0, lanes.Count).First(i => lanes.TryGetInfo(i, out var info) && info.Target == AutomationTarget.Tempo);
        var points = lanes.GetPoints(lane);
        var field = window.FindControl<Panel>("BpmHost")!.Children.OfType<DragNumber>().Single();
        var chip = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReenableAutoBtn");
        check(field.IsEnabled && AutomationMarker.GetState(field) == AutomationState.Automated && !chip.IsVisible,
            $"BPM can be edited and is marked automated (enabled {field.IsEnabled}, {AutomationMarker.GetState(field)})");
        Shot("1-automated");

        var at = field.TranslatePoint(new Point(field.Bounds.Width / 2, field.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left); Settle(50);
        check(engine.Transport.IsTempoAutomated, "pressing the field changes nothing yet");
        for (int i = 1; i <= 20; i++) { window.MouseMove(at + new Point(0, -2 * i)); pump(); }
        window.MouseUp(at + new Point(0, -40), MouseButton.Left);
        Settle();
        check(!engine.Transport.IsTempoAutomated && lanes.IsOverridden(lane) && Math.Abs(engine.Transport.Bpm - field.Value) < 0.01
              && AutomationMarker.GetState(field) == AutomationState.Overridden && chip.IsVisible,
            $"dragging BPM takes the tempo over ({engine.Transport.Bpm:0.00}, {AutomationMarker.GetState(field)}, chip {chip.IsVisible})");
        check(lanes.GetPoints(lane).SequenceEqual(points), "the lane keeps its points");
        Shot("2-taken-over");

        Call("OnReenableAutomation", null, new Avalonia.Interactivity.RoutedEventArgs()); Settle();
        check(engine.Transport.IsTempoAutomated && AutomationMarker.GetState(field) == AutomationState.Automated && !chip.IsVisible,
            "Re-enable automation gives the tempo back");

        if (shots is not null)
        {
            var strip = window.GetVisualDescendants().First(v => v.GetType().GetMethod("EditTempoRange", Flags) is not null);
            strip.GetType().GetMethod("EditTempoRange", Flags)!.Invoke(strip, [true]);
            Shot("3-range-edit");
        }
        window.Close();
    }
}
