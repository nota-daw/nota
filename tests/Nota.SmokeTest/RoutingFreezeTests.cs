// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RoutingFreezeTests
{
    private const int Rate = 48000;
    private static float[] Render(Nota.Engine.Engine e, int frames = 4096, int rate = Rate)
    {
        e.Transport.Stop(); e.Transport.Seek(0); e.Transport.Play();
        var output = new float[frames * 2];
        for (int off = 0; off < frames; off += 256)
        {
            var block = new float[Math.Min(256, frames - off) * 2];
            e.RenderOffline(block, block.Length / 2, rate); block.CopyTo(output, off * 2);
        }
        return output;
    }
    private static bool Freeze(Nota.Engine.Engine e, Track track, double length = 0.5)
    {
        e.Transport.Stop(); e.Transport.Seek(0);
        long frames = track.BeginFreeze(length); // exact capture, no reverb tail
        e.Transport.Play();
        for (long done = 0; done < frames; done += 256)
        { int n = (int)Math.Min(256, frames - done); e.RenderOffline(new float[n * 2], n, Rate); }
        e.Transport.Stop(); track.EndFreeze();
        return frames > 4096 && track.IsFrozen;
    }
    private static double Difference(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs((double)x - y)).Max();
    private static int UnityDelay(Track track)
    {
        int fx = track.Devices.AddAudioEffectIndex(1);
        track.Devices.SetAudioEffectParameter(fx, 0, 0); track.Devices.SetAudioEffectParameter(fx, 1, 1);
        track.Devices.SetAudioEffectParameter(fx, 4, 0); track.Devices.SetAudioEffectParameter(fx, 10, 0); track.Devices.SetAudioEffectParameter(fx, 7, 5);
        return fx;
    }
    public static IEnumerable<(bool, string)> Run()
    {
        string path = Path.Combine(Path.GetTempPath(), "nota-route-freeze-" + Guid.NewGuid().ToString("N") + ".wav");
        string inverse = path + ".inverse.wav";
        WavWriter.WriteStereo(path, 2, Rate, i => (0.08 * Math.Sin(2 * Math.PI * 337 * i / Rate), 0));
        WavWriter.WriteStereo(inverse, 2, Rate, i => (-0.08 * Math.Sin(2 * Math.PI * 337 * i / Rate), 0));
        try
        {
            foreach (bool soloDuringCapture in new[] { false, true })
            using (var e = new Nota.Engine.Engine())
            {
                e.Diagnostics.RenderThreads = 4;
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var source = e.Tracks.AddAudio(); var receiver = e.Tracks.AddAudio(); var other = e.Tracks.AddAudio();
                source.SetPan(-1); receiver.SetPan(-1); source.Clips.AddAudio(path, 0);
                int gain = receiver.Devices.AddAudioEffectIndex(4); receiver.Devices.SetAudioEffectParameter(gain, 0, -6);
                source.RouteOutputTo(receiver); e.RenderOffline(new float[128], 64, Rate);
                var live = Render(e);
                other.SetSolo(soloDuringCapture); bool frozen = Freeze(e, receiver); other.SetSolo(false);
                var playback = Render(e);
                yield return (frozen && live.Max(Math.Abs) > 0.01 && Difference(live, playback) < 1e-6,
                    $"freezing a receiver prints incoming audio once and ignores unrelated Solo while capturing (solo={soloDuringCapture}, diff={Difference(live, playback):G3})");
                source.SetMute(true); var mutedSource = Render(e);
                yield return (Difference(live, mutedSource) < 1e-6,
                    "a frozen receiver retains its captured input after the live source is muted");
                receiver.Unfreeze(); var silent = Render(e); source.SetMute(false); var restored = Render(e);
                yield return (!receiver.IsFrozen && silent.All(x => x == 0) && Difference(live, restored) < 1e-6,
                    "unfreezing restores the live main input and linear effects without retaining cached audio");
            }
            using (var e = new Nota.Engine.Engine())
            {
                e.Diagnostics.RenderThreads = 4;
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var source = e.Tracks.AddAudio(); var receiver = e.Tracks.AddAudio(); var other = e.Tracks.AddAudio(); var ret = e.Tracks.AddReturn()!;
                foreach (var t in new[] { source, receiver, ret }) t.SetPan(-1);
                source.Clips.AddAudio(path, 0); receiver.Clips.AddAudio(path, 0);
                int gain = receiver.Devices.AddAudioEffectIndex(4); receiver.Devices.SetAudioEffectParameter(gain, 0, -6);
                source.RouteOutputTo(receiver); source.SetSend(e.Tracks.GetReturnIndex(ret.Id), 0.5f);
                ret.RouteOutputTo(receiver); e.RenderOffline(new float[128], 64, Rate);
                var live = Render(e); other.SetSolo(true);
                bool frozen = new TrackFreezer().Freeze(e, receiver.Id, 0.5, restoreLoop: false, restoreMetronome: false);
                other.SetSolo(false);
                var printed = Render(e); source.SetMute(true); var retained = Render(e);
                yield return (frozen && live.Max(Math.Abs) > 0.01 && Difference(live, printed) < 1e-6 && Difference(live, retained) < 1e-6,
                    "the app TrackFreezer service captures own audio plus main and Return inputs once, including upstream paths under unrelated Solo");
                receiver.Unfreeze(); var ownOnly = Render(e);
                yield return (Difference(ownOnly, live.Select(x => x * 0.4f).ToArray()) < 1e-6,
                    "unfreeze restores the receiver's own audio while its independent main/send source remains muted");
            }
            using (var e = new Nota.Engine.Engine())
            {
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var target = e.Tracks.AddAudio(); var delayed = e.Tracks.AddAudio();
                target.SetPan(-1); delayed.SetPan(-1);
                target.Clips.AddAudio(path, 0); delayed.Clips.AddAudio(inverse, 0);
                UnityDelay(delayed); UnityDelay(delayed); e.RenderOffline(new float[128], 64, Rate);
                double before = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                bool frozen = Freeze(e, target); double after = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                int extra = UnityDelay(delayed);
                double retimed = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                delayed.Devices.RemoveAudioEffect(extra);
                yield return (retimed < 1e-6 && target.GetMainOutput() == -2,
                    $"an implicit-route frozen print stays aligned when another track gains latency (null={retimed:G3})");
                byte[] legacy = target.GetFreezeState()[..^16]; target.SetFreezeState(legacy);
                double reopened = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                yield return (frozen && target.GetMainOutput() == -2 && before < 1e-6 && after < 1e-6 && reopened < 1e-6,
                    "ordinary legacy routing preserves flat-PDC freeze playback, including older blobs without routing metadata");
            }
            using (var e = new Nota.Engine.Engine())
            {
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var source = e.Tracks.AddAudio(); var receiver = e.Tracks.AddAudio(); var dry = e.Tracks.AddAudio();
                foreach (var t in new[] { source, receiver, dry }) t.SetPan(-1);
                source.Clips.AddAudio(path, 0); dry.Clips.AddAudio(inverse, 0);
                int sourceFx = UnityDelay(source); UnityDelay(receiver);
                source.RouteOutputTo(receiver); e.RenderOffline(new float[128], 64, Rate);
                double NullPeak() => Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                double live = NullPeak(); bool frozen = Freeze(e, receiver); double playback = NullPeak();
                yield return (frozen && live < 1e-6 && playback < 1e-6,
                    $"frozen incoming routing retains cumulative merge PDC (live null={live:G3}, frozen null={playback:G3})");
                byte[] state = receiver.GetFreezeState(); receiver.Unfreeze(); receiver.SetFreezeState(state);
                double restored = NullPeak();
                yield return (receiver.IsFrozen && restored < 1e-6,
                    $"freeze state round-trip preserves its cumulative routing latency (null={restored:G3})");
                byte[] invalid = (byte[])state.Clone();
                BitConverter.GetBytes(double.NaN).CopyTo(invalid, invalid.Length - sizeof(double));
                receiver.SetFreezeState(invalid); bool rejectsInvalid = receiver.GetFreezeState().SequenceEqual(state);
                receiver.SetFreezeState(state[..^8]); rejectsInvalid &= receiver.GetFreezeState().SequenceEqual(state);
                byte[] legacy = state[..^16]; receiver.SetFreezeState(legacy);
                bool acceptsLegacy = receiver.IsFrozen && receiver.GetFreezeState().SequenceEqual(legacy);
                receiver.SetFreezeState(state);
                yield return (rejectsInvalid && acceptsLegacy,
                    "freeze routing footer rejects nonfinite/truncated metadata atomically and still reads legacy PCM blobs");
                string bundle = Path.Combine(Path.GetTempPath(), "nota-freeze-bundle-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var warnings = new List<string>();
                    var doc = ProjectService.Capture(e.Project(), new(120, 0, false, false), warnings);
                    ProjectService.Save(doc, bundle, e.Audio); using var reopened = new Nota.Engine.Engine();
                    warnings.AddRange(ProjectService.Apply(ProjectService.Load(bundle), reopened.Project(), bundle));
                    var reopenedReceiver = reopened.Tracks.At(1)!;
                    double peak = Render(reopened).Skip(2048).Max(x => Math.Abs((double)x));
                    yield return (warnings.Count == 0 && reopenedReceiver.IsFrozen && peak < 1e-6,
                        $"saved bundle restores the frozen incoming mix and cumulative routing PDC (null={peak:G3})");
                }
                finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
                // Compare after the resampled clip's edge fade and its 960-frame delay.
                double exported = Render(e, rate: 96000).Skip(4096).Max(x => Math.Abs((double)x));
                yield return (receiver.Devices.LatencySamples == 960 && exported < 1e-6,
                    $"frozen routing latency scales for a different export sample rate (latency={receiver.Devices.LatencySamples}, null={exported:G3})");
                UnityDelay(source); source.Devices.SetAudioEffectParameter(sourceFx, 7, 10); double changedUpstream = NullPeak();
                yield return (source.Devices.LatencySamples > receiver.Devices.LatencySamples && changedUpstream < 1e-6,
                    $"live upstream latency changes cannot retime a frozen receiver's captured mix (null={changedUpstream:G3})");
            }
            using (var e = new Nota.Engine.Engine())
            {
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var source = e.Tracks.AddAudio(); var receiver = e.Tracks.AddAudio(); var dry = e.Tracks.AddAudio();
                foreach (var t in new[] { source, receiver, dry }) t.SetPan(-1);
                source.Clips.AddAudio(path, 0); dry.Clips.AddAudio(inverse, 0);
                foreach (var t in new[] { source, receiver }) for (int i = 0; i < 72; ++i)
                { int fx = UnityDelay(t); t.Devices.SetAudioEffectParameter(fx, 7, 10); }
                source.RouteOutputTo(receiver); e.RenderOffline(new float[128], 64, Rate);
                double Peak() => Render(e, 100000).Skip(140000).Max(x => Math.Abs((double)x));
                double live = Peak(); bool liveAudible = e.Mixer.TryReadTrackMeter(receiver.Id, out var liveMeter) && MathF.Max(liveMeter.PeakLeft, liveMeter.PeakRight) > 0.01f;
                bool frozen = Freeze(e, receiver, 8); double printed = Peak();
                bool frozenAudible = e.Mixer.TryReadTrackMeter(receiver.Id, out var frozenMeter) && MathF.Max(frozenMeter.PeakLeft, frozenMeter.PeakRight) > 0.01f;
                yield return (frozen && liveAudible && frozenAudible && receiver.Devices.LatencySamples > 65535 && live < 1e-6 && printed < 1e-6,
                    $"cumulative main PDC and frozen mix exceed the old 65535-frame ceiling (latency={receiver.Devices.LatencySamples}, live={live:G3}, frozen={printed:G3})");
                e.Tracks.Remove(source); double withoutSource = Peak();
                yield return (receiver.GetMainOutput() == -2 && withoutSource < 1e-6,
                    $"a 69120-frame frozen print stays aligned after deleting the last explicit main source (null={withoutSource:G3})");
            }
        }
        finally { File.Delete(path); File.Delete(inverse); }
    }
}
