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

internal static class SamplerChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string Sample(string name, double rate)
            {
                string path = Path.Combine(dir.FullName, name);
                using var wav = new WavWriter(path, 48000, 1, WavBitDepth.Float32);
                var data = Enumerable.Range(0, 4800).Select(i => (float)(.5 * Math.Sin(i * rate))).ToArray();
                wav.WriteFrames(data, data.Length);
                return path;
            }
            using var engine = new Engine();
            var track = engine.Tracks.AddSampler(Sample("one.wav", .03), 60, false);
            var program = new SamplerSliceProgram { Enabled = true, Cuts = [new(2400, true)] };
            check(track.SetInstrumentStateUndoable(program.Encode()), "Sampler loads a manual cut");
            var ticks = new List<Action>();
            var context = new DeviceCardContext(track.Id, ticks.Add, () => { }, (_, _, _, _) => { }, v => ticks.Add(v),
                _ => { }, () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
                targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History,
                midi: engine.Midi, transport: engine.Transport, samples: new Nota.Application.Samples.SampleProvenance(engine.Tracks));
            var window = new Window { Width = 760, Height = 260, Content = new SamplerInstrumentCard().Build(context) };
            window.Show();
            pump();
            var wave = window.GetVisualDescendants().OfType<SamplerSliceWave>().Single();
            var panel = window.GetVisualDescendants().OfType<SamplerSlicePanel>().Single();
            var remove = (Border)typeof(SamplerSlicePanel).GetField("_removeBtn",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(panel)!;
            long Selected() => (long)typeof(SamplerSliceWave).GetField("_selected",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(wave)!;
            var point = wave.TranslatePoint(new Point(wave.Bounds.Width / 2, wave.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            pump();
            check(Selected() == 2400 && remove.Cursor != Cursor.Default, "Sampler selects the cut and enables removal");
            check(track.SetSamplerSample(Sample("two.wav", .06), 60), "Sampler replaces the source");
            foreach (var tick in ticks) tick();
            pump();
            check(Selected() == 0 && remove.Cursor == Cursor.Default, "Sampler drops the previous source selection on refresh");
            window.Close();
            pump();
        }
        finally { dir.Delete(true); }
    }
}
