// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoMapMoveTests
{
    private static bool At(AutomationPoint[] points, double beat, float value) =>
        points.Any(p => Math.Abs(p.Beat - beat) < 1e-6 && Math.Abs(p.Value - value) < 1e-5);

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-tempo-move-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string wav = Path.Combine(dir, "two-seconds.wav");
            WavWriter.WriteStereo(wav, 2, 48000, _ => (.1, .1));
            foreach (int method in new[] { 0, 1, 2, 3 }) // single, cross-track, block, cross-track block
            foreach (bool slowSource in new[] { false, true })
            foreach (bool locked in new[] { false, true })
            {
                using var e = new Nota.Engine.Engine(); e.Transport.SetBpm(120); e.RenderOffline(new float[2], 1, 48000);
                e.SetTempoPoints(new[] { new TempoPoint(0, 120), new TempoPoint(4, 60) });
                double source = slowSource ? 8 : 0, destination = slowSource ? 0 : 8;
                double sourceLen = slowSource ? 2 : 4, destLen = slowSource ? 4 : 2;
                int src = e.Tracks.AddAudio().Id, dst = method % 2 == 0 ? src : e.Tracks.AddAudio().Id;
                int clip = e.Tracks.FindById(src)!.Clips.AddAudio(wav, source);
                int srcLane = e.Tracks.FindById(src)?.Automation.Add(AutomationTarget.Volume, -1, -1) ?? -1;
                int dstLane = dst == src ? srcLane : e.Tracks.FindById(dst)?.Automation.Add(AutomationTarget.Volume, -1, -1) ?? -1;
                var sourcePoints = new[] {
                    new AutomationPoint(source, .1f), new AutomationPoint(source + sourceLen * .25, .2f),
                    new AutomationPoint(source + sourceLen * .75, .3f), new AutomationPoint(source + sourceLen, .4f),
                    new AutomationPoint(source + sourceLen + 1, .5f) };
                var destinationPoints = new[] { new AutomationPoint(destination + .25, .99f),
                    new AutomationPoint(destination + destLen + .5, .88f) };
                e.Tracks.FindById(src)!.Automation.SetPoints(srcLane, dst == src
                    ? sourcePoints.Concat(destinationPoints).OrderBy(p => p.Beat).ToArray() : sourcePoints);
                if (dst != src) e.Tracks.FindById(dst)!.Automation.SetPoints(dstLane, destinationPoints);
                var beforeSrc = e.Tracks.FindById(src)?.Automation.GetPoints(srcLane) ?? [];
                var beforeDst = e.Tracks.FindById(dst)?.Automation.GetPoints(dstLane) ?? [];
                e.Tracks.AutomationLock = locked; e.History.Clear();
                if (method == 0) e.Tracks.FindById(src)!.Clips.Move(clip, destination);
                else if (method == 1) e.Tracks.FindById(src)!.Clips.MoveTo(clip, e.Tracks.FindById(dst)!, destination);
                else e.Tracks.MoveClipBlock([new(src, clip, dst, destination)]);
                var afterSrc = e.Tracks.FindById(src)?.Automation.GetPoints(srcLane) ?? [];
                var afterDst = e.Tracks.FindById(dst)?.Automation.GetPoints(dstLane) ?? [];
                string label = $"method {method}, slow source {slowSource}, locked {locked}";
                if (locked)
                    yield return (afterSrc.SequenceEqual(beforeSrc) && afterDst.SequenceEqual(beforeDst),
                        $"tempo move: locked automation stays unchanged ({label})");
                else
                {
                    yield return (!afterSrc.Any(p => p.Beat >= source - 1e-6 && p.Beat <= source + sourceLen + 1e-6)
                        && At(afterSrc, source + sourceLen + 1, .5f),
                        $"tempo move: lift the whole source span and keep its neighbor ({label})");
                    yield return (sourcePoints.Take(4).All(p => At(afterDst, destination + p.Beat - source, p.Value))
                        && !afterDst.Any(p => p.Value == .99f) && At(afterDst, destination + destLen + .5, .88f),
                        $"tempo move: carry every point and clear only the destination span ({label})");
                }
                yield return (e.History.Undo() && (e.Tracks.FindById(src)?.Automation.GetPoints(srcLane) ?? []).SequenceEqual(beforeSrc)
                    && (e.Tracks.FindById(dst)?.Automation.GetPoints(dstLane) ?? []).SequenceEqual(beforeDst)
                    && e.History.Redo() && (e.Tracks.FindById(src)?.Automation.GetPoints(srcLane) ?? []).SequenceEqual(afterSrc)
                    && (e.Tracks.FindById(dst)?.Automation.GetPoints(dstLane) ?? []).SequenceEqual(afterDst),
                    $"tempo move: undo and redo restore both automation snapshots ({label})");
            }
            foreach (bool block in new[] { false, true })
            {
                using var e = new Nota.Engine.Engine(); e.Transport.SetBpm(120); e.RenderOffline(new float[2], 1, 48000);
                e.SetTempoPoints(new[] { new TempoPoint(0, 120), new TempoPoint(4, 60) });
                int src = e.Tracks.AddAudio().Id, dst = e.Tracks.AddAudio().Id; e.Tracks.FindById(src)?.Devices.AddAudioEffectIndex(0);
                int clip = e.Tracks.FindById(src)!.Clips.AddAudio(wav, 0);
                int volume = e.Tracks.FindById(src)?.Automation.Add(AutomationTarget.Volume, -1, -1) ?? -1;
                int device = e.Tracks.FindById(src)?.Automation.Add(AutomationTarget.DeviceParameter, 0, 0) ?? -1;
                var points = new[] { new AutomationPoint(1, .2f), new AutomationPoint(3, .3f), new AutomationPoint(5, .5f) };
                e.Tracks.FindById(src)!.Automation.SetPoints(volume, points); e.Tracks.FindById(src)!.Automation.SetPoints(device, points);
                if (block) e.Tracks.MoveClipBlock([new(src, clip, dst, 8.0)]);
                else e.Tracks.FindById(src)!.Clips.MoveTo(clip, e.Tracks.FindById(dst)!, 8);
                yield return ((e.Tracks.FindById(src)?.Automation.GetPoints(device) ?? []).SequenceEqual(points) && e.Tracks.LastMoveKeptDeviceAutomation
                    && !At(e.Tracks.FindById(src)?.Automation.GetPoints(volume) ?? [], 3, .3f) && At(e.Tracks.FindById(dst)?.Automation.GetPoints(0) ?? [], 11, .3f),
                    $"tempo move: mismatched layouts carry the complete mix span and retain device automation, block {block}");
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
