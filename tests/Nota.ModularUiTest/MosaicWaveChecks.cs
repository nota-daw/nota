// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Mosaic;
using Nota.Engine;
using Nota.Infrastructure;

internal static class MosaicWaveChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var dir = Directory.CreateTempSubdirectory("nota-wave-");
        try
        {
            string Sample(string name, float level)
            {
                string path = Path.Combine(dir.FullName, name);
                using var wav = new WavWriter(path, 48000, 1, WavBitDepth.Float32);
                wav.WriteFrames(Enumerable.Repeat(level, 4800).ToArray(), 4800);
                return path;
            }

            using var engine = new Engine();
            var track = engine.Tracks.AddInstrument(InstrumentKind.Mosaic);
            var program = MosaicProgram.Single(Sample("first.wav", 0.2f), 60, "Two zones");
            program.Files.Add(Sample("second.wav", 0.8f));
            program.Zones.Add(new MosaicZone { File = 1, Root = 72 });
            bool ready = track.SetMosaicProgram(program.Serialize())
                && SpinWait.SpinUntil(() => track.TryGetMosaicStatus(out var status) && status.State == 2, 5000);
            check(ready, "Mosaic loads both waveform fixtures");
            if (!ready) return;
            engine.RenderOffline(new float[512], 256, 48000);

            var chain = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio,
                midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
            var window = new Window { Width = 900, Height = 360, Content = chain };
            var ui = MosaicInstrumentCard.Ui(engine.ProjectGeneration, track.Id);
            var saved = (ui.Tab, ui.Zone);
            try
            {
                ui.Tab = 1;
                ui.Zone = 0;
                window.Show();
                chain.Show(track.Id);
                pump();
                SamplerWaveView Wave() => chain.GetVisualDescendants().OfType<SamplerWaveView>().Single(w => w.IsEffectivelyVisible);
                // Keep both controls alive so a stale live callback is observable after the rebuild.
                var field = typeof(SamplerWaveView).GetField("_info", BindingFlags.Instance | BindingFlags.NonPublic)!;
                string Info(SamplerWaveView view) => (string)field.GetValue(view)!;
                var old = Wave();
                string first = Info(old);
                chain.Refresh();
                pump();
                var current = Wave();
                check(old != current && first.Contains("first.wav") && Info(current) == first,
                    "Rebuilding Mosaic creates a new waveform for the same sample");
                ui.Zone = 1;
                chain.RefreshSynthLive();
                pump();
                check(Info(current).Contains("second.wav") && Info(old) == first,
                    "Changing the sample updates only the rebuilt Mosaic waveform");
            }
            finally
            {
                window.Close();
                pump();
                (ui.Tab, ui.Zone) = saved;
            }
        }
        finally { dir.Delete(recursive: true); }
    }
}
