// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MainRoutingParallelTests
{
    private const int Rate = 48000;
    public static IEnumerable<(bool, string)> Run()
    {
        string path = Path.Combine(Path.GetTempPath(), "nota-main-waves-" + Guid.NewGuid().ToString("N") + ".wav");
        var random = new Random(1110);
        WavWriter.WriteStereo(path, 2, Rate, _ => (random.NextDouble() * 0.08 - 0.04, random.NextDouble() * 0.08 - 0.04));
        try
        {
            (float[] Audio, double WorkerMs) Complex(int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var last = e.Tracks.AddAudio(); var group = e.Tracks.AddGroup();
                var buses = new[] { e.Tracks.AddAudio(), e.Tracks.AddAudio() };
                last.Devices.AddAudioEffectIndex(0); group.Devices.AddAudioEffectIndex(2);
                foreach (var bus in buses) { bus.Devices.AddAudioEffectIndex(0); bus.Devices.AddAudioEffectIndex(4); bus.RouteOutputTo(group); }
                group.RouteOutputTo(last);
                var r0 = e.Tracks.AddReturn()!; var r1 = e.Tracks.AddReturn()!;
                r0.Devices.AddAudioEffectIndex(2); r1.Devices.AddAudioEffectIndex(0);
                r0.RouteOutputTo(r1); r1.RouteOutputTo(last);
                var tracks = new Track[8]; var comps = new int[8];
                for (int i = 0; i < tracks.Length; ++i)
                {
                    var t = tracks[i] = e.Tracks.AddAudio();
                    t.Clips.AddAudio(path, 0); t.SetVolume(0.12f);
                    t.SetPan((i - 3.5f) / 4);
                    // Consecutive planar effects must use each actual worker's scratch.
                    t.Devices.AddAudioEffectIndex(0); t.Devices.AddAudioEffectIndex(4);
                    comps[i] = t.Devices.AddAudioEffectIndex(1); t.Devices.AddAudioEffectIndex(2);
                    t.RouteOutputTo(buses[i % 2]); t.SetSend(i % 2, 0.15f);
                }
                tracks[0].Devices.SetAudioEffectSidechainSource(comps[0], tracks[3].Id);
                tracks[4].Devices.SetAudioEffectSidechainSource(comps[4], tracks[5].Id);
                tracks[5].Devices.SetAudioEffectSidechainSource(comps[5], tracks[4].Id);
                int rkIdx = tracks[6].Devices.AddAudioEffectIndex(5);
                var rk = tracks[6].Devices.EffectRackAt(rkIdx);
                int chain = rk.AddChain(0);
                int child = rk.AddAudioEffect(chain, 1);
                tracks[6].SetRoutingSidechain(rkIdx, chain, 1, child, new(tracks[7].Id, -1, true, 0, 1));
                // An External MIDI adapter keeps its serial processing contract in
                // a wave which also contains worker-capable audio processors.
                e.Midi.AddTestPort("main-waves"); var external = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
                external.SetExternalMidi("test:main-waves", 1); external.DisconnectOutput();
                var inst = e.Tracks.AddInstrument(); inst.Devices.SetInstrument(0); inst.SetVolume(0.1f);
                inst.RouteOutputTo(buses[0]); external.SetMidiSources([inst.Id]);
                int clip = inst.Clips.AddMidi(0, 4); inst.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.5f)]);
                var block = new float[512 * 2]; e.RenderOffline(block, 512, Rate); e.Transport.Seek(0); e.Transport.Play();
                var output = new float[block.Length * 40]; double start = e.Diagnostics.RenderThreadsCpuSeconds;
                for (int i = 0; i < 40; ++i) { e.RenderOffline(block, 512, null); block.CopyTo(output, i * block.Length); }
                return (output, (e.Diagnostics.RenderThreadsCpuSeconds - start) * 1000);
            }
            var serial = Complex(0); var parallel = Complex(4);
            yield return (serial.Audio.SequenceEqual(parallel.Audio) && parallel.Audio.Max(Math.Abs) > 0.001f && parallel.WorkerMs > 1,
                $"custom main DAG: independent branches, buses, returns, planar/rack FX and MIDI are bit-identical on 0/4 workers; workers participate ({parallel.WorkerMs:F1} ms)");

            using (var e = new Nota.Engine.Engine())
            {
                e.Diagnostics.RenderThreads = 4;
                e.Transport.SetMetronome(false);
                for (int i = 0; i < 4; ++i)
                { var t = e.Tracks.AddAudio(); t.Clips.AddAudio(path, 0); t.Devices.AddAudioEffectIndex(4); t.RouteOutputToMaster(); }
                var block = new float[1024]; e.RenderOffline(block, 512, Rate); e.Transport.Play(); e.Diagnostics.RenderDeviceBlock(block, 512);
                double start = e.Diagnostics.RenderThreadsCpuSeconds;
                for (int i = 0; i < 64; ++i) e.Diagnostics.RenderDeviceBlock(block, 512);
                double workerMs = (e.Diagnostics.RenderThreadsCpuSeconds - start) * 1000;
                yield return (workerMs < 10 && block.Max(Math.Abs) > 0.001f,
                    $"light custom main routing leaves real-time helpers parked ({workerMs:F2} ms worker CPU)");
            }
            using (var e = new Nota.Engine.Engine())
            {
                e.Diagnostics.RenderThreads = 4;
                e.Transport.SetMetronome(false);
                for (int i = 0; i < 256; ++i)
                {
                    var t = e.Tracks.AddAudio(); t.Clips.AddAudio(path, 0); t.SetVolume(0.005f);
                    t.Devices.AddAudioEffectIndex(2); t.Devices.AddAudioEffectIndex(2); t.RouteOutputToMaster();
                }
                var block = new float[128]; e.RenderOffline(block, 64, Rate); e.Transport.Play();
                double start = e.Diagnostics.RenderThreadsCpuSeconds;
                for (int i = 0; i < 120; ++i) e.Diagnostics.RenderDeviceBlock(block, 64);
                double workerMs = (e.Diagnostics.RenderThreadsCpuSeconds - start) * 1000;
                yield return (workerMs > 1 && block.Max(Math.Abs) > 0.001f,
                    $"overloaded custom main routing joins the shared adaptive real-time pool ({workerMs:F1} ms worker CPU)");
            }
            using (var e = new Nota.Engine.Engine())
            {
                e.Diagnostics.RenderThreads = 4;
                e.Transport.SetMetronome(false);
                var a = e.Tracks.AddAudio(); var b = e.Tracks.AddAudio(); var source = e.Tracks.AddAudio();
                source.Clips.AddAudio(path, 0); source.Devices.AddAudioEffectIndex(2); source.RouteOutputTo(a);
                e.RenderOffline(new float[512], 256, Rate); e.Transport.Play();
                long blocks = 0; bool stop = false; Exception? error = null;
                var render = new Thread(() => {
                    try
                    {
                        var buffer = new float[512];
                        while (!Volatile.Read(ref stop)) { e.RenderOffline(buffer, 256, null); Interlocked.Increment(ref blocks); }
                    }
                    catch (Exception ex) { error = ex; }
                });
                render.Start();
                try
                {
                    for (int round = 0; round < 2; ++round)
                    {
                        var added = new List<Track>();
                        for (int i = 0; i < 24; ++i)
                        {
                            var t = e.Tracks.AddAudio(); t.Clips.AddAudio(path, 0); t.Devices.AddAudioEffectIndex(2);
                            t.RouteOutputTo(i % 2 == 0 ? a : b); added.Add(t);
                            source.RouteOutputTo(i % 2 == 0 ? b : a);
                            e.History.Undo(); e.History.Redo(); Thread.Sleep(1);
                        }
                        foreach (var t in added) e.Tracks.Remove(t);
                    }
                    SpinWait.SpinUntil(() => Interlocked.Read(ref blocks) >= 100 || error is not null, TimeSpan.FromSeconds(2));
                }
                finally { Volatile.Write(ref stop, true); render.Join(); }
                yield return (error is null && blocks >= 100,
                    $"custom main snapshots survive concurrent route undo/redo and 48 track additions/removals ({blocks} blocks, error={error?.Message ?? "none"})");
            }
        }
        finally { File.Delete(path); }
    }
}
