// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MasterCvRoutingTests
{
    private static float Tick(Nota.Engine.Engine e)
    {
        var buffer = new float[512];
        for (int i = 0; i < 8; ++i) e.RenderOffline(buffer, 256, 48000);
        return buffer.Max(Math.Abs);
    }

    private static CvRoute Route(int mod, Track track, int device) =>
        new(0, mod, -1, -1, -1, -1, 0, track.Id, device, -1, -1, 0, 1, 2);

    private static int Lfo(Nota.Engine.Engine e, Track track)
    {
        int id = track.Modulation.AddId((ModulatorKind)0);
        track.Modulation.SetFieldById(id, 0, 3);
        track.Modulation.SetFieldById(id, 1, 0);
        return id;
    }

    private static IEnumerable<(bool, string)> Segmented()
    {
        const int rate = 48000, split = 256;
        string wave = Path.Combine(Path.GetTempPath(), "nota-master-segment-" + Guid.NewGuid().ToString("N") + ".wav");
        WavWriter.WriteStereo(wave, 2, rate, i => (0.05 * Math.Sin(2 * Math.PI * 337 * i / rate), 0.0));
        try
        {
            float[] Render(bool joined, bool realtime, bool nested, int frames, bool loop, bool countIn)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.Lookahead = LookaheadMode.Off;
                var source = e.Tracks.AddAudio();
                var master = e.Tracks.Master;
                source.SetPan(-1);
                e.Transport.SetMetronome(false);
                source.Clips.AddAudio(wave, 0);
                int dev = master.Devices.AddAudioEffectIndex(nested ? 5 : 4);
                int chain = -1, child = -1;
                if (nested)
                {
                    var rack = master.Devices.EffectRackAt(dev);
                    while (rack.ChainCount > 0) rack.RemoveChain(0);
                    chain = rack.AddChain(-1);
                    child = rack.AddAudioEffect(chain, 4);
                    rack.DryWet = 1;
                }
                int mod = Lfo(e, source);
                source.Modulation.SetFieldById(mod, 2, 30);
                source.Modulation.SetFieldById(mod, 5, 0.45f);
                int link = source.Modulation.SetCvRoute(0, Route(mod, master, dev) with { TargetChain = chain, TargetSlot = child });
                if (link < 0) throw new InvalidOperationException("Unable to connect Master CV fixture");
                if (loop) e.Transport.SetLoop(true, 0, 2400 / 24000.0);
                else if (!countIn) e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(split / 24000.0, 90)]);
                e.RenderOffline(new float[split * 2], split, rate);
                e.Transport.Seek(loop ? (2400 - split) / 24000.0 : 0);
                if (countIn)
                {
                    e.Transport.SetBpm(120);
                    e.Transport.SetTimeSignature(4, 4);
                    e.Transport.SetCountIn(1);
                    e.Transport.PlayWithCountIn();
                    // Warm up to exactly 256 frames before the end of the count-in.
                    e.RenderOffline(new float[(96000 - split) * 2], 96000 - split, rate);
                    if (e.Transport.PositionBeats != 0 || e.Transport.CountInBeats <= 0)
                        throw new InvalidOperationException("Count-in fixture did not reach the launch boundary");
                }
                else e.Transport.Play();
                float[] Step(int count)
                {
                    var b = new float[count * 2];
                    if (realtime) e.Diagnostics.RenderDeviceBlock(b, count);
                    else e.RenderOffline(b, count, rate);
                    return b;
                }
                var audio = joined ? Step(frames) : Step(split).Concat(Step(frames - split)).ToArray();
                if (countIn && (e.Transport.CountInBeats != 0 || e.Transport.PositionBeats <= 0))
                    throw new InvalidOperationException("Count-in fixture did not start playback");
                return audio;
            }
            foreach (var (nested, loop, countIn, frames) in new[]
            {
                (false, false, false, split * 2), (true, false, false, split * 2),
                (false, true, false, split * 2), (true, true, false, split * 2),
                (false, false, true, split * 2), (true, false, true, split * 2),
                (false, false, false, 16384 + split * 2),
            })
            {
                var separate = Render(false, false, nested, frames, loop, countIn);
                var offline = Render(true, false, nested, frames, loop, countIn);
                float splitDiff = offline.Zip(separate, (a, b) => Math.Abs(a - b)).Max();
                float realtimeDiff = frames > 16384 ? 0
                    : offline.Zip(Render(true, true, nested, frames, loop, countIn), (a, b) => Math.Abs(a - b)).Max();
                string boundary = countIn ? "count-in ending mid-block"
                    : loop ? "loop wrap" : frames > 16384 ? "tempo split in a long export" : "tempo split";
                yield return (splitDiff < 1e-6f && realtimeDiff < 1e-6f && separate.Max(Math.Abs) > 0.01f,
                    $"Master {(nested ? "rack child" : "root device")} CV follows a {boundary} (split delta {splitDiff:G3}, realtime delta {realtimeDiff:G3})");
            }
        }
        finally { File.Delete(wave); }
    }

    private static IEnumerable<(bool, string)> PartitionedLfo()
    {
        const int rate = 48000, frames = 32768;
        string wave = Path.Combine(Path.GetTempPath(), $"nota-cv-partitions-{Guid.NewGuid():N}.wav");
        WavWriter.WriteStereo(wave, 1, rate, _ => (0.01, 0.01));
        try
        {
            float[] Render(bool realtime, params int[] blocks)
            {
                using var engine = new Nota.Engine.Engine();
                engine.Diagnostics.Lookahead = LookaheadMode.Off;
                var track = engine.Tracks.AddAudio();
                var master = engine.Tracks.Master;
                track.Clips.AddAudio(wave, 0);
                int gain = master.Devices.AddAudioEffectIndex(4);
                int lfo = Lfo(engine, track);
                track.Modulation.SetFieldById(lfo, 0, 0); // sine
                track.Modulation.SetFieldById(lfo, 2, 11);
                if (track.Modulation.SetCvRoute(0, Route(lfo, master, gain)) < 0)
                    throw new InvalidOperationException("Unable to connect LFO to master gain");
                var buffer = new float[16384];
                engine.RenderOffline(buffer, 8192, rate);
                engine.Transport.Seek(0);
                engine.Transport.Play();
                var pcm = new float[frames * 2];
                for (int offset = 0, block = 0; offset < frames; ++block)
                {
                    int n = Math.Min(blocks[block % blocks.Length], frames - offset);
                    if (realtime) engine.Diagnostics.RenderDeviceBlock(buffer, n);
                    else engine.RenderOffline(buffer, n, sampleRate: null);
                    Array.Copy(buffer, 0, pcm, offset * 2, n * 2);
                    offset += n;
                }
                return pcm;
            }
            var live = Render(true, 64);
            var odd = Render(true, 1, 127, 509, 32, 251);
            var bounce = Render(false, 8192);
            yield return (live.Max() - live.Min() > 0.01 && live.SequenceEqual(odd) && live.SequenceEqual(bounce),
                $"Modular LFO to master gain preserves PCM across variable callbacks and bounce (max deltas {live.Zip(odd, (a,b) => Math.Abs(a-b)).Max():G4}, {live.Zip(bounce, (a,b) => Math.Abs(a-b)).Max():G4})");
        }
        finally { File.Delete(wave); }
    }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in PartitionedLfo()) yield return result;
        foreach (var result in Segmented()) yield return result;
        using (var e = new Nota.Engine.Engine())
        {
            var owner = e.Tracks.AddInstrument();
            var master = e.Tracks.Master;
            int gain = master.Devices.AddAudioEffectIndex(4);
            int mod = Lfo(e, owner);
            e.Midi.NoteOn(owner, 60, 0.15f);
            float min = master.Devices.GetAudioEffectParameterMin(gain, 0);
            master.Devices.SetAudioEffectParameter(gain, 0, min);
            float quiet = Tick(e);
            e.History.Clear();
            int link = owner.Modulation.SetCvRoute(0, Route(mod, master, gain));
            ulong identity = owner.Modulation.GetRoutingCvId(link);
            float driven = Tick(e);
            bool changed = master.Devices.GetAudioEffectParameter(gain, 0) > min && driven > quiet * 4 && driven > 0.01;
            bool undone = e.History.Undo();
            Tick(e);
            bool restoredBase = master.Devices.GetAudioEffectParameter(gain, 0) == min;
            bool redone = e.History.Redo();
            Tick(e);
            yield return (link == 0 && changed && undone && restoredBase && redone
                && owner.Modulation.GetRoutingCvId(0) == identity,
                $"normal-track CV drives actual Master audio and undo restores its base (peak {quiet:0.00000} → {driven:0.00000})");

            int follower = master.Modulation.AddId((ModulatorKind)1); // Envelope follower
            Tick(e);
            yield return (master.Modulation.GetValueById(follower) > 0,
                "Master envelope followers receive the actual preceding Master output meter");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var target = e.Tracks.AddAudio();
            int normal = target.Devices.AddAudioEffectIndex(4);
            var master = e.Tracks.Master;
            int source = master.Devices.AddAudioEffectIndex(4);
            int mod = Lfo(e, master);
            int math = master.Modulation.AddId((ModulatorKind)5);
            master.Modulation.SetModulatorInput(math, 10, mod);
            float sourceValue = master.Devices.GetAudioEffectParameterMin(source, 0)
                + 0.5f * (master.Devices.GetAudioEffectParameterMax(source, 0) - master.Devices.GetAudioEffectParameterMin(source, 0));
            master.Devices.SetAudioEffectParameter(source, 0, sourceValue);
            var paramRoute = new CvRoute(1, -1, source, -1, -1, 0, 0, target.Id, normal, -1, -1, 0, 1, 2);
            int link = master.Modulation.SetCvRoute(0, paramRoute);
            ulong identity = master.Modulation.GetRoutingCvId(link);
            Tick(e);
            float expected = target.Devices.GetAudioEffectParameterMin(normal, 0)
                + 0.75f * (target.Devices.GetAudioEffectParameterMax(normal, 0) - target.Devices.GetAudioEffectParameterMin(normal, 0));
            yield return (link == 0 && Math.Abs(target.Devices.GetAudioEffectParameter(normal, 0) - expected) < 1e-4
                && target.Modulation.IsDeviceParameterModulated(normal, 0)
                && master.Modulation.GetValueById(math) == master.Modulation.GetValueById(mod),
                "Master-owned parameter sources, modulation readback and stateful Math participate in processing");
            target.Devices.SetAudioEffectParameter(normal, 0, 0);
            Tick(e);
            yield return (master.Modulation.GetCvLinkBase(link) == 0,
                "editing a parameter driven by a Master-owned CV updates its stored modulation base");
            master.Devices.AddAudioEffectIndex(1);
            master.Devices.MoveAudioEffect(source, 1);
            Tick(e);
            yield return (master.Modulation.GetCvLinkSourceDevice(0) == 1 && master.Modulation.GetRoutingCvId(0) == identity,
                "moving a Master source device remaps its parameter link without losing its identity");
            target.Devices.AddAudioEffectIndex(1);
            target.Devices.MoveAudioEffect(normal, 1);
            Tick(e);
            yield return (master.Modulation.GetCvLinkDevice(0) == 1 && master.Modulation.GetRoutingCvId(0) == identity,
                "moving an ordinary target remaps a Master-owned link as well as ordinary owners");
            e.History.Clear();
            int targetRack = target.Devices.GroupDevices(-1, 0, false, 1, 1);
            Tick(e);
            yield return (targetRack >= 0 && master.Modulation.GetCvLinkPath(0).TargetChain == 0
                && master.Modulation.GetCvLinkPath(0).TargetSlot == 0
                && target.Devices.EffectRackAt(targetRack).GetChainDeviceParameter(0, 0, 0) == expected
                && e.History.Undo() && !e.History.CanUndo
                && master.Modulation.GetCvLinkDevice(0) == 1 && master.Modulation.GetCvLinkPath(0).TargetChain == -1,
                "grouping a target into a rack rewrites Master-owned CV references and undo restores the root address");
            e.History.Clear();
            int sourceRack = master.Devices.GroupDevices(-1, 0, false, 1, 1);
            Tick(e);
            yield return (sourceRack >= 0 && master.Modulation.GetCvLinkPath(0).SourceChain == 0
                && master.Modulation.GetCvLinkPath(0).SourceSlot == 0
                && target.Devices.GetAudioEffectParameter(1, 0) == expected && e.History.Undo() && !e.History.CanUndo
                && master.Modulation.GetCvLinkSourceDevice(0) == 1 && master.Modulation.GetCvLinkPath(0).SourceChain == -1,
                "grouping a Master source into its rack preserves real modulation and stable undo addresses");
            int rackIdx = master.Devices.AddAudioEffectIndex(5);
            var rack = master.Devices.EffectRackAt(rackIdx);
            int chain = rack.AddChain(0);
            int child = rack.AddAudioEffect(chain, 4);
            int nested = target.Modulation.SetCvRoute(0, Route(Lfo(e, target), master, rackIdx) with { TargetChain = chain, TargetSlot = child });
            Tick(e);
            yield return (nested == 0 && rack.GetChainDeviceParameter(chain, child, 0) > 0,
                "a normal source drives an actual parameter inside a Master Audio Effect Rack");

            string bundle = Path.Combine(Path.GetTempPath(), "nota-master-cv-" + Guid.NewGuid().ToString("N"));
            try
            {
                var captureWarnings = new List<string>();
                var doc = ProjectService.Capture(e.Project(), new(120, 0, false, false), captureWarnings);
                yield return (doc.Tracks[0].CvLinks.Single().TargetTrack == -2 && doc.Master?.CvLinks?.Count == 1 && doc.Master.Modulators?.Count == 2,
                    "Master CV targets use a distinct document sentinel and Master-owned sources/links are captured");
                ProjectService.Save(doc, bundle, e.Audio);
                using var restored = new Nota.Engine.Engine();
                var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
                var restoredTrack = restored.Tracks.At(0)!;
                var restoredMaster = restored.Tracks.Master;
                Tick(restored);
                yield return (captureWarnings.Count == 0 && warnings.Count == 0
                    && restoredMaster.Modulation.CvLinkCount == 1
                    && restoredTrack.Modulation.GetCvLinkTargetTrack(0) == restoredMaster.Id
                    && restoredMaster.Modulation.Count == 2
                    && restoredMaster.Devices.EffectRackAt(rackIdx).GetChainDeviceParameter(chain, child, 0) > 0
                    && Math.Abs(restoredTrack.Devices.GetAudioEffectParameter(1, 0) - expected) < 1e-4,
                    "bundle reopen restores Master devices before cross-target links and resumes real modulation in both directions");
            }
            finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
            e.History.Clear();
            yield return (master.Modulation.RemoveRoutingCv(identity)
                && !target.Modulation.IsDeviceParameterModulated(1, 0)
                && target.Devices.GetAudioEffectParameter(1, 0) == 0
                && e.History.Undo() && !e.History.CanUndo && master.Modulation.GetRoutingCvId(0) == identity,
                "Master-owned CV disconnect restores base and undoes as one stable graph transaction");
        }
    }
}
