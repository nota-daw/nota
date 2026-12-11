// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RoutingFreezeTests
{
    private const int Rate = 48000;
    private static float[] Render(NotaEngine e, int frames = 4096, int rate = Rate)
    {
        e.StopTransport(); e.Seek(0); e.Play();
        var output = new float[frames * 2];
        for (int off = 0; off < frames; off += 256)
        {
            var block = new float[Math.Min(256, frames - off) * 2];
            e.RenderOffline(block, block.Length / 2, rate); block.CopyTo(output, off * 2);
        }
        return output;
    }
    private static bool Freeze(NotaEngine e, int track, double length = 0.5)
    {
        e.StopTransport(); e.Seek(0);
        long frames = e.BeginBounce(track, length); // exact capture, no reverb tail
        e.Play();
        for (long done = 0; done < frames; done += 256)
        { int n = (int)Math.Min(256, frames - done); e.RenderOffline(new float[n * 2], n, Rate); }
        e.StopTransport(); e.EndFreeze(track);
        return frames > 4096 && e.IsTrackFrozen(track);
    }
    private static double Difference(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs((double)x - y)).Max();
    private static int UnityDelay(NotaEngine e, int track)
    {
        int fx = e.AddBuiltinDevice(track, 1);
        e.DeviceSetParam(track, fx, 0, 0); e.DeviceSetParam(track, fx, 1, 1);
        e.DeviceSetParam(track, fx, 4, 0); e.DeviceSetParam(track, fx, 10, 0); e.DeviceSetParam(track, fx, 7, 5);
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
            using (var e = new NotaEngine { RenderThreads = 4 })
            {
                e.SetBpm(120); e.SetMetronome(false);
                int source = e.AddAudioTrack(), receiver = e.AddAudioTrack(), other = e.AddAudioTrack();
                e.SetTrackPan(source, -1); e.SetTrackPan(receiver, -1); e.AddAudioClip(source, path, 0);
                int gain = e.AddBuiltinDevice(receiver, 4); e.DeviceSetParam(receiver, gain, 0, -6);
                e.SetTrackMainOutput(source, receiver); e.RenderOffline(new float[128], 64, Rate);
                var live = Render(e);
                e.SetTrackSolo(other, soloDuringCapture); bool frozen = Freeze(e, receiver); e.SetTrackSolo(other, false);
                var playback = Render(e);
                yield return (frozen && live.Max(Math.Abs) > 0.01 && Difference(live, playback) < 1e-6,
                    $"freezing a receiver prints incoming audio once and ignores unrelated Solo while capturing (solo={soloDuringCapture}, diff={Difference(live, playback):G3})");
                e.SetTrackMute(source, true); var mutedSource = Render(e);
                yield return (Difference(live, mutedSource) < 1e-6,
                    "a frozen receiver retains its captured input after the live source is muted");
                e.UnfreezeTrack(receiver); var silent = Render(e); e.SetTrackMute(source, false); var restored = Render(e);
                yield return (!e.IsTrackFrozen(receiver) && silent.All(x => x == 0) && Difference(live, restored) < 1e-6,
                    "unfreezing restores the live main input and linear effects without retaining cached audio");
            }
            using (var e = new NotaEngine { RenderThreads = 4 })
            {
                e.SetBpm(120); e.SetMetronome(false);
                int source = e.AddAudioTrack(), receiver = e.AddAudioTrack(), other = e.AddAudioTrack(), ret = e.AddReturnTrack();
                foreach (int t in new[] { source, receiver, ret }) e.SetTrackPan(t, -1);
                e.AddAudioClip(source, path, 0); e.AddAudioClip(receiver, path, 0);
                int gain = e.AddBuiltinDevice(receiver, 4); e.DeviceSetParam(receiver, gain, 0, -6);
                e.SetTrackMainOutput(source, receiver); e.SetTrackSend(source, e.TrackReturnIndex(ret), 0.5f);
                e.SetTrackMainOutput(ret, receiver); e.RenderOffline(new float[128], 64, Rate);
                var live = Render(e); e.SetTrackSolo(other, true);
                bool frozen = new TrackFreezer().Freeze(e.RawEngine, receiver, 0.5, restoreLoop: false, restoreMetronome: false);
                e.SetTrackSolo(other, false);
                var printed = Render(e); e.SetTrackMute(source, true); var retained = Render(e);
                yield return (frozen && live.Max(Math.Abs) > 0.01 && Difference(live, printed) < 1e-6 && Difference(live, retained) < 1e-6,
                    "the app TrackFreezer service captures own audio plus main and Return inputs once, including upstream paths under unrelated Solo");
                e.UnfreezeTrack(receiver); var ownOnly = Render(e);
                yield return (Difference(ownOnly, live.Select(x => x * 0.4f).ToArray()) < 1e-6,
                    "unfreeze restores the receiver's own audio while its independent main/send source remains muted");
            }
            using (var e = new NotaEngine())
            {
                e.SetBpm(120); e.SetMetronome(false);
                int target = e.AddAudioTrack(), delayed = e.AddAudioTrack();
                e.SetTrackPan(target, -1); e.SetTrackPan(delayed, -1);
                e.AddAudioClip(target, path, 0); e.AddAudioClip(delayed, inverse, 0);
                UnityDelay(e, delayed); UnityDelay(e, delayed); e.RenderOffline(new float[128], 64, Rate);
                double before = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                bool frozen = Freeze(e, target); double after = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                int extra = UnityDelay(e, delayed);
                double retimed = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                e.RemoveDevice(delayed, extra);
                yield return (retimed < 1e-6 && e.GetTrackMainOutput(target) == -2,
                    $"an implicit-route frozen print stays aligned when another track gains latency (null={retimed:G3})");
                byte[] legacy = e.GetFreezeState(target)[..^16]; e.SetFreezeState(target, legacy);
                double reopened = Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                yield return (frozen && e.GetTrackMainOutput(target) == -2 && before < 1e-6 && after < 1e-6 && reopened < 1e-6,
                    "ordinary legacy routing preserves flat-PDC freeze playback, including older blobs without routing metadata");
            }
            using (var e = new NotaEngine())
            {
                e.SetBpm(120); e.SetMetronome(false);
                int source = e.AddAudioTrack(), receiver = e.AddAudioTrack(), dry = e.AddAudioTrack();
                foreach (int t in new[] { source, receiver, dry }) e.SetTrackPan(t, -1);
                e.AddAudioClip(source, path, 0); e.AddAudioClip(dry, inverse, 0);
                int sourceFx = UnityDelay(e, source); UnityDelay(e, receiver);
                e.SetTrackMainOutput(source, receiver); e.RenderOffline(new float[128], 64, Rate);
                double NullPeak() => Render(e).Skip(2048).Max(x => Math.Abs((double)x));
                double live = NullPeak(); bool frozen = Freeze(e, receiver); double playback = NullPeak();
                yield return (frozen && live < 1e-6 && playback < 1e-6,
                    $"frozen incoming routing retains cumulative merge PDC (live null={live:G3}, frozen null={playback:G3})");
                byte[] state = e.GetFreezeState(receiver); e.UnfreezeTrack(receiver); e.SetFreezeState(receiver, state);
                double restored = NullPeak();
                yield return (e.IsTrackFrozen(receiver) && restored < 1e-6,
                    $"freeze state round-trip preserves its cumulative routing latency (null={restored:G3})");
                byte[] invalid = (byte[])state.Clone();
                BitConverter.GetBytes(double.NaN).CopyTo(invalid, invalid.Length - sizeof(double));
                e.SetFreezeState(receiver, invalid); bool rejectsInvalid = e.GetFreezeState(receiver).SequenceEqual(state);
                e.SetFreezeState(receiver, state[..^8]); rejectsInvalid &= e.GetFreezeState(receiver).SequenceEqual(state);
                byte[] legacy = state[..^16]; e.SetFreezeState(receiver, legacy);
                bool acceptsLegacy = e.IsTrackFrozen(receiver) && e.GetFreezeState(receiver).SequenceEqual(legacy);
                e.SetFreezeState(receiver, state);
                yield return (rejectsInvalid && acceptsLegacy,
                    "freeze routing footer rejects nonfinite/truncated metadata atomically and still reads legacy PCM blobs");
                string bundle = Path.Combine(Path.GetTempPath(), "nota-freeze-bundle-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var warnings = new List<string>();
                    var doc = ProjectService.Capture(e, new(120, 0, false, false), warnings);
                    ProjectService.Save(doc, bundle, e); using var reopened = new NotaEngine();
                    warnings.AddRange(ProjectService.Apply(ProjectService.Load(bundle), reopened, bundle));
                    reopened.TryGetTrackInfo(1, out var info); double peak = Render(reopened).Skip(2048).Max(x => Math.Abs((double)x));
                    yield return (warnings.Count == 0 && reopened.IsTrackFrozen(info.Id) && peak < 1e-6,
                        $"saved bundle restores the frozen incoming mix and cumulative routing PDC (null={peak:G3})");
                }
                finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
                // Compare after the resampled clip's edge fade and its 960-frame delay.
                double exported = Render(e, rate: 96000).Skip(4096).Max(x => Math.Abs((double)x));
                yield return (e.TrackLatencySamples(receiver) == 960 && exported < 1e-6,
                    $"frozen routing latency scales for a different export sample rate (latency={e.TrackLatencySamples(receiver)}, null={exported:G3})");
                UnityDelay(e, source); e.DeviceSetParam(source, sourceFx, 7, 10); double changedUpstream = NullPeak();
                yield return (e.TrackLatencySamples(source) > e.TrackLatencySamples(receiver) && changedUpstream < 1e-6,
                    $"live upstream latency changes cannot retime a frozen receiver's captured mix (null={changedUpstream:G3})");
            }
            using (var e = new NotaEngine())
            {
                e.SetBpm(120); e.SetMetronome(false);
                int source = e.AddAudioTrack(), receiver = e.AddAudioTrack(), dry = e.AddAudioTrack();
                foreach (int t in new[] { source, receiver, dry }) e.SetTrackPan(t, -1);
                e.AddAudioClip(source, path, 0); e.AddAudioClip(dry, inverse, 0);
                foreach (int t in new[] { source, receiver }) for (int i = 0; i < 72; ++i)
                { int fx = UnityDelay(e, t); e.DeviceSetParam(t, fx, 7, 10); }
                e.SetTrackMainOutput(source, receiver); e.RenderOffline(new float[128], 64, Rate);
                double Peak() => Render(e, 100000).Skip(140000).Max(x => Math.Abs((double)x));
                double live = Peak(); bool liveAudible = e.TryGetTrackMeter(receiver, out var liveMeter) && liveMeter.Peak > 0.01f;
                bool frozen = Freeze(e, receiver, 8); double printed = Peak();
                bool frozenAudible = e.TryGetTrackMeter(receiver, out var frozenMeter) && frozenMeter.Peak > 0.01f;
                yield return (frozen && liveAudible && frozenAudible && e.TrackLatencySamples(receiver) > 65535 && live < 1e-6 && printed < 1e-6,
                    $"cumulative main PDC and frozen mix exceed the old 65535-frame ceiling (latency={e.TrackLatencySamples(receiver)}, live={live:G3}, frozen={printed:G3})");
                e.RemoveTrack(source); double withoutSource = Peak();
                yield return (e.GetTrackMainOutput(receiver) == -2 && withoutSource < 1e-6,
                    $"a 69120-frame frozen print stays aligned after deleting the last explicit main source (null={withoutSource:G3})");
            }
        }
        finally { File.Delete(path); File.Delete(inverse); }
    }
}
