// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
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
                using var e = new NotaEngine { RenderThreads = threads };
                e.SetBpm(120); e.SetMetronome(false);
                int last = e.AddAudioTrack(), group = e.AddGroupTrack();
                int[] buses = [e.AddAudioTrack(), e.AddAudioTrack()];
                e.AddBuiltinDevice(last, 0); e.AddBuiltinDevice(group, 2);
                foreach (int bus in buses) { e.AddBuiltinDevice(bus, 0); e.AddBuiltinDevice(bus, 4); e.SetTrackMainOutput(bus, group); }
                e.SetTrackMainOutput(group, last);
                int r0 = e.AddReturnTrack(), r1 = e.AddReturnTrack();
                e.AddBuiltinDevice(r0, 2); e.AddBuiltinDevice(r1, 0);
                e.SetTrackMainOutput(r0, r1); e.SetTrackMainOutput(r1, last);
                int[] tracks = new int[8], comps = new int[8];
                for (int i = 0; i < tracks.Length; ++i)
                {
                    int t = tracks[i] = e.AddAudioTrack();
                    e.AddAudioClip(t, path, 0); e.SetTrackVolume(t, 0.12f);
                    e.SetTrackPan(t, (i - 3.5f) / 4);
                    // Consecutive planar effects must use each actual worker's scratch.
                    e.AddBuiltinDevice(t, 0); e.AddBuiltinDevice(t, 4);
                    comps[i] = e.AddBuiltinDevice(t, 1); e.AddBuiltinDevice(t, 2);
                    e.SetTrackMainOutput(t, buses[i % 2]); e.SetTrackSend(t, i % 2, 0.15f);
                }
                e.SetDeviceSidechainSource(tracks[0], comps[0], tracks[3]);
                e.SetDeviceSidechainSource(tracks[4], comps[4], tracks[5]);
                e.SetDeviceSidechainSource(tracks[5], comps[5], tracks[4]);
                int rk = e.AddBuiltinDevice(tracks[6], 5), chain = e.RackDevAddChain(tracks[6], rk, 0);
                int child = e.RackDevAddChainDevice(tracks[6], rk, chain, 1);
                e.SetRoutingSidechain(tracks[6], rk, chain, 1, child, new(tracks[7], -1, true, 0, 1));
                // An External MIDI adapter keeps its serial processing contract in
                // a wave which also contains worker-capable audio processors.
                e.MidiTestPortAdd("main-waves"); int external = e.AddExternalMidiTrack();
                e.SetExternalMidi(external, "test:main-waves", 1); e.SetTrackMainOutput(external, -1);
                int inst = e.AddInstrumentTrack(); e.SetTrackBuiltinInstrument(inst, 0); e.SetTrackVolume(inst, 0.1f);
                e.SetTrackMainOutput(inst, buses[0]); e.SetTrackMidiSources(external, [inst]);
                int clip = e.AddMidiClip(inst, 0, 4); e.SetClipNotes(inst, clip, [new NotaNote(60, 0, 1, 0.5f)]);
                var block = new float[512 * 2]; e.RenderOffline(block, 512, Rate); e.Seek(0); e.Play();
                var output = new float[block.Length * 40]; double start = e.RenderThreadsCpuSeconds;
                for (int i = 0; i < 40; ++i) { e.RenderOffline(block, 512); block.CopyTo(output, i * block.Length); }
                return (output, (e.RenderThreadsCpuSeconds - start) * 1000);
            }
            var serial = Complex(0); var parallel = Complex(4);
            yield return (serial.Audio.SequenceEqual(parallel.Audio) && parallel.Audio.Max(Math.Abs) > 0.001f && parallel.WorkerMs > 1,
                $"custom main DAG: independent branches, buses, returns, planar/rack FX and MIDI are bit-identical on 0/4 workers; workers participate ({parallel.WorkerMs:F1} ms)");

            using (var e = new NotaEngine { RenderThreads = 4 })
            {
                e.SetMetronome(false);
                for (int i = 0; i < 4; ++i)
                { int t = e.AddAudioTrack(); e.AddAudioClip(t, path, 0); e.AddBuiltinDevice(t, 4); e.SetTrackMainOutput(t, e.MasterTrackId); }
                var block = new float[1024]; e.RenderOffline(block, 512, Rate); e.Play(); e.RenderDeviceBlock(block, 512);
                double start = e.RenderThreadsCpuSeconds;
                for (int i = 0; i < 64; ++i) e.RenderDeviceBlock(block, 512);
                double workerMs = (e.RenderThreadsCpuSeconds - start) * 1000;
                yield return (workerMs < 10 && block.Max(Math.Abs) > 0.001f,
                    $"light custom main routing leaves real-time helpers parked ({workerMs:F2} ms worker CPU)");
            }
            using (var e = new NotaEngine { RenderThreads = 4 })
            {
                e.SetMetronome(false);
                for (int i = 0; i < 256; ++i)
                {
                    int t = e.AddAudioTrack(); e.AddAudioClip(t, path, 0); e.SetTrackVolume(t, 0.005f);
                    e.AddBuiltinDevice(t, 2); e.AddBuiltinDevice(t, 2); e.SetTrackMainOutput(t, e.MasterTrackId);
                }
                var block = new float[128]; e.RenderOffline(block, 64, Rate); e.Play();
                double start = e.RenderThreadsCpuSeconds;
                for (int i = 0; i < 120; ++i) e.RenderDeviceBlock(block, 64);
                double workerMs = (e.RenderThreadsCpuSeconds - start) * 1000;
                yield return (workerMs > 1 && block.Max(Math.Abs) > 0.001f,
                    $"overloaded custom main routing joins the shared adaptive real-time pool ({workerMs:F1} ms worker CPU)");
            }
            using (var e = new NotaEngine { RenderThreads = 4 })
            {
                e.SetMetronome(false);
                int a = e.AddAudioTrack(), b = e.AddAudioTrack(), source = e.AddAudioTrack();
                e.AddAudioClip(source, path, 0); e.AddBuiltinDevice(source, 2); e.SetTrackMainOutput(source, a);
                e.RenderOffline(new float[512], 256, Rate); e.Play();
                long blocks = 0; bool stop = false; Exception? error = null;
                var render = new Thread(() => {
                    try
                    {
                        var buffer = new float[512];
                        while (!Volatile.Read(ref stop)) { e.RenderOffline(buffer, 256); Interlocked.Increment(ref blocks); }
                    }
                    catch (Exception ex) { error = ex; }
                });
                render.Start();
                try
                {
                    for (int round = 0; round < 2; ++round)
                    {
                        var ids = new List<int>();
                        for (int i = 0; i < 24; ++i)
                        {
                            int t = e.AddAudioTrack(); e.AddAudioClip(t, path, 0); e.AddBuiltinDevice(t, 2);
                            e.SetTrackMainOutput(t, i % 2 == 0 ? a : b); ids.Add(t);
                            e.SetTrackMainOutput(source, i % 2 == 0 ? b : a);
                            e.Undo(); e.Redo(); Thread.Sleep(1);
                        }
                        foreach (int t in ids) e.RemoveTrack(t);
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
