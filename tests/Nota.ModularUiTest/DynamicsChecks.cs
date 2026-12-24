// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

internal static class DynamicsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        foreach (int kind in new[] { 19, 13 })
        {
            var track = engine.Tracks.AddAudio();
            var devices = track.Devices;
            if (!devices.AddAudioEffect(kind)!.TryGetIndex(out int index)) throw new InvalidOperationException();
            DeviceView.SetSize(devices, index, CardSize.S);
            var ticks = new List<Action>();
            var context = new DeviceCardContext(track.Id, ticks.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
                () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
                targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History, midi: engine.Midi);
            Control body = kind == 19 ? new ShutterDeviceBody().Build(context, index) : new DynamicEqDeviceBody().Build(context, index);
            var window = new Window { Width = 420, Height = 260, Content = body };
            window.Show();
            pump();
            var knob = body.GetVisualDescendants().OfType<Knob>().First(k => k.IsEffectivelyVisible);
            float[] Read() => Enumerable.Range(0, devices.GetAudioEffectParameterCount(index))
                .Select(p => devices.GetAudioEffectParameter(index, p)).ToArray();
            int target = kind == 19 ? 0 : DynEq.P(body.GetVisualDescendants().OfType<DynamicEqCurve>().Single().SelectedBand, DynEq.FreqF);
            var before = Read();
            var point = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), window)!.Value;
            double initial = knob.Value;
            var end = new Point(point.X, point.Y + (initial > .5 ? 24 : -24));
            window.MouseDown(point, MouseButton.Left);
            window.MouseMove(end);
            pump();
            var after = Read();
            check(before[target] != after[target] && before.Where((v, i) => v != after[i]).Count() == 1,
                $"Dynamics {kind} edits only parameter {target}");
            double held = knob.Value;
            devices.SetAudioEffectParameter(index, target, before[target]);
            foreach (var tick in ticks) tick();
            check(knob.Dragging && held != initial && knob.Value == held, $"Dynamics {kind} retains the drag during refresh");
            window.MouseUp(end, MouseButton.Left);
            pump();
            foreach (var tick in ticks) tick();
            check(!knob.Dragging && Math.Abs(knob.Value - initial) < .0001, $"Dynamics {kind} resumes refresh after release");
            window.Close();
            pump();
        }
    }
}
