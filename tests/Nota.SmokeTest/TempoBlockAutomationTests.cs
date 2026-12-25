// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// Every block destination must be cleared before any captured automation is inserted.

using Nota.Engine;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoBlockAutomationTests
{
    private static readonly AutomationTarget[] Targets = { AutomationTarget.Volume, AutomationTarget.Pan, AutomationTarget.DeviceParameter };
    private static bool Has(AutomationPoint[] points, double beat, float value) =>
        points.Any(p => Math.Abs(p.Beat - beat) < 1e-6 && Math.Abs(p.Value - value) < 1e-6);
    private static bool SamePoints(AutomationPoint[][] a, AutomationPoint[][] b) =>
        a.Zip(b).All(p => p.First.SequenceEqual(p.Second));
    private static AutomationPoint[][] Points(Nota.Engine.Engine e, int track) => Targets.Select(target =>
    {
        for (int lane = 0; lane < (e.Tracks.FindById(track)?.Automation.Count ?? 0); ++lane)
            if (e.Tracks.FindById(track)!.Automation.TryGetInfo(lane, out var info) && info.Target == target) return e.Tracks.FindById(track)?.Automation.GetPoints(lane) ?? [];
        return Array.Empty<AutomationPoint>();
    }).ToArray();
    private static (double, double, long, long)[] Clips(Nota.Engine.Engine e, int track)
    {
        var clips = new List<(double, double, long, long)>();
        for (int i = 0; e.Tracks.FindById(track)!.Clips.TryGetAudioClipInfo(i, out var c); ++i)
            clips.Add((c.StartBeat, c.SourceOffsetFrames, c.LengthFrames, c.SampleId));
        return clips.OrderBy(c => c.Item1).ToArray();
    }

    public static IEnumerable<(bool, string)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota-block-automation-" + Guid.NewGuid().ToString("N") + ".wav");
        WavWriter.WriteStereo(wav, 2, 48000, _ => (.1, -.1));
        try
        {
            foreach (var (firstBpm, lastBpm, mapped) in new[] { (60.0, 120.0, true),
                (120.0, 60.0, true), (120.0, 120.0, false) })
            // duplicate, paste, range paste, move, matched cross-move, mismatched
            // cross-move, cross-paste, cross-paste with new lanes, shifted paste.
            foreach (int scenario in Enumerable.Range(0, 9))
            {
                AutomationPoint[][]? previousOrder = null;
                foreach (bool reverse in new[] { false, true })
                {
                    using var e = new Nota.Engine.Engine(); e.Transport.SetBpm(firstBpm); e.RenderOffline(new float[2], 1, 48000);
                    double sourceLen = 2 * firstBpm / 60, blockEnd = 2 * sourceLen;
                    double destLen = 2 * lastBpm / 60;
                    if (mapped) e.SetTempoPoints(new[] { new TempoPoint(0, firstBpm), new TempoPoint(blockEnd, lastBpm) });
                    int src = e.Tracks.AddAudio().Id; e.Tracks.FindById(src)?.Devices.AddAudioEffectIndex(0);
                    bool cross = scenario is >= 4 and <= 7, moving = scenario is >= 3 and <= 5;
                    bool missingLanes = scenario == 7;
                    int dst = cross ? e.Tracks.AddAudio().Id : src;
                    if (cross) e.Tracks.FindById(dst)?.Devices.AddAudioEffectIndex(scenario == 5 ? 1 : 0);
                    e.Tracks.FindById(src)!.Clips.AddAudio(wav, 0); e.Tracks.FindById(src)!.Clips.AddAudio(wav, sourceLen);
                    if (scenario == 8) e.Tracks.FindById(src)!.Clips.AddAudio(wav, blockEnd); // forces a shared non-overlap shift
                    double destination = blockEnd + (scenario == 8 ? destLen : 0);
                    var carried = new[] { new AutomationPoint(sourceLen * .25, .1f), new AutomationPoint(sourceLen * .75, .2f),
                        new AutomationPoint(sourceLen * 1.25, .3f), new AutomationPoint(sourceLen * 1.75, .4f) };
                    var landing = new List<AutomationPoint> { new(destination + .25, .95f),
                        new(destination + sourceLen + destLen - .25, .96f), new(destination + sourceLen + destLen + .5, .97f) };
                    bool gap = destLen < sourceLen;
                    if (gap) landing.Add(new(destination + (destLen + sourceLen) * .5, .98f));
                    for (int lane = 0; lane < Targets.Length; ++lane)
                    {
                        int sourceLane = e.Tracks.FindById(src)?.Automation.Add(Targets[lane], lane == 2 ? 0 : -1, lane == 2 ? 0 : -1) ?? -1;
                        e.Tracks.FindById(src)!.Automation.SetPoints(sourceLane, cross ? carried : carried.Concat(landing).OrderBy(p => p.Beat).ToArray());
                        if (cross && !missingLanes)
                        {
                            int targetLane = e.Tracks.FindById(dst)?.Automation.Add(Targets[lane], lane == 2 ? 0 : -1, lane == 2 ? 0 : -1) ?? -1;
                            e.Tracks.FindById(dst)!.Automation.SetPoints(targetLane, landing.OrderBy(p => p.Beat).ToArray());
                        }
                    }
                    Nota.Engine.ClipRef[] selection = reverse ? [new(src, 1), new(src, 0)] : [new(src, 0), new(src, 1)];
                    var beforeSrc = Points(e, src); var beforeDst = Points(e, dst);
                    var beforeSrcClips = Clips(e, src); var beforeDstClips = Clips(e, dst);
                    int beforeLaneCount = e.Tracks.FindById(dst)?.Automation.Count ?? 0;
                    bool copied = scenario == 2 ? e.Tracks.CopyRange(new[] { src }, 0, blockEnd) : e.Tracks.CopyClipBlock(selection);
                    e.History.Clear();
                    bool edited;
                    if (scenario == 0) edited = e.Tracks.DuplicateClipBlock(selection) > 0;
                    else if (moving)
                        edited = e.Tracks.MoveClipBlock(selection.Select(c => new Nota.Engine.ClipPlacementMove(src, c.Index, dst, blockEnd + c.Index * sourceLen)).ToArray());
                    else edited = e.Tracks.PasteClipBlock(blockEnd, dst) == 2;
                    var afterSrc = Points(e, src); var afterDst = Points(e, dst);
                    var afterSrcClips = Clips(e, src); var afterDstClips = Clips(e, dst);
                    int afterLaneCount = e.Tracks.FindById(dst)?.Automation.Count ?? 0;
                    string label = $"scenario {scenario}, {firstBpm}→{lastBpm}, mapped {mapped}, reverse {reverse}";
                    bool Carries(int lane) => lane < 2 || !cross || scenario == 4;
                    yield return (copied && edited && Enumerable.Range(0, 3).All(lane => !Carries(lane) ||
                        carried.All(p => Has(afterDst[lane], destination + p.Beat, p.Value))),
                        $"block automation: retain every copied point ({label})");
                    yield return (Enumerable.Range(0, 3).All(lane => Carries(lane)
                        ? !afterDst[lane].Any(p => p.Value is .95f or .96f) && (missingLanes ||
                            Has(afterDst[lane], destination + sourceLen + destLen + .5, .97f)) &&
                            (!gap || missingLanes || Has(afterDst[lane], destination + (destLen + sourceLen) * .5, .98f))
                        : afterDst[lane].SequenceEqual(beforeDst[lane])),
                        $"block automation: clear only carried lanes and destination spans ({label})");
                    yield return (Enumerable.Range(0, 3).All(lane => carried.All(p =>
                        Has(afterSrc[lane], p.Beat, p.Value) == (!moving || !Carries(lane)))) &&
                        (!missingLanes || afterLaneCount == 2),
                        $"block automation: preserve source/filter rules and create only needed lanes ({label})");
                    if (previousOrder is not null)
                        yield return (SamePoints(previousOrder, afterDst),
                            $"block automation: both selection orders produce identical automation ({label})");
                    previousOrder = afterDst;
                    yield return (e.History.Undo() && !e.History.CanUndo && SamePoints(Points(e, src), beforeSrc) &&
                        SamePoints(Points(e, dst), beforeDst) && (e.Tracks.FindById(dst)?.Automation.Count ?? 0) == beforeLaneCount &&
                        Clips(e, src).SequenceEqual(beforeSrcClips) && Clips(e, dst).SequenceEqual(beforeDstClips) &&
                        e.History.Redo() && SamePoints(Points(e, src), afterSrc) && SamePoints(Points(e, dst), afterDst) &&
                        (e.Tracks.FindById(dst)?.Automation.Count ?? 0) == afterLaneCount && Clips(e, src).SequenceEqual(afterSrcClips) &&
                        Clips(e, dst).SequenceEqual(afterDstClips),
                        $"block automation: undo/redo restores the whole block in one step ({label})");
                }
            }
        }
        finally { File.Delete(wav); }
    }
}
