// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MasterCvRoutingTests
{
    private static float Tick(NotaEngine e)
    {
        var buffer = new float[512];
        for (int i = 0; i < 8; ++i) e.RenderOffline(buffer, 256, 48000);
        return buffer.Max(Math.Abs);
    }
    private static CvRouting Route(int mod, int track, int device) => new(0, mod, -1, -1, -1, -1, 0, track, device, -1, -1, 0, 1, 2);
    private static int Lfo(NotaEngine e, int track)
    { int id = e.ModulatorAdd(track, 0); e.ModulatorSet(track, id, 0, 3); e.ModulatorSet(track, id, 1, 0); return id; }

    public static IEnumerable<(bool, string)> Run()
    {
        using (var e = new NotaEngine())
        {
            int owner = e.AddInstrumentTrack(), master = e.MasterTrackId, gain = e.AddBuiltinDevice(master, 4), mod = Lfo(e, owner);
            e.TrackNoteOn(owner, 60, 0.15f);
            float min = e.DeviceParamMin(master, gain, 0); e.DeviceSetParam(master, gain, 0, min);
            float quiet = Tick(e); e.ClearUndoHistory();
            int link = e.SetRoutingCv(owner, 0, Route(mod, master, gain)); ulong identity = e.RoutingCvId(owner, link);
            float driven = Tick(e); bool changed = e.DeviceGetParam(master, gain, 0) > min && driven > quiet * 4 && driven > 0.01;
            bool undone = e.Undo(); Tick(e);
            bool restoredBase = e.DeviceGetParam(master, gain, 0) == min;
            bool redone = e.Redo(); Tick(e);
            yield return (link == 0 && changed && undone && restoredBase && redone && e.RoutingCvId(owner, 0) == identity,
                $"normal-track CV drives actual Master audio and undo restores its base (peak {quiet:0.00000} → {driven:0.00000})");

            int follower = e.ModulatorAdd(master, 1); // Envelope follower
            Tick(e);
            yield return (e.ModulatorValue(master, follower) > 0,
                "Master envelope followers receive the actual preceding Master output meter");
        }
        using (var e = new NotaEngine())
        {
            int target = e.AddAudioTrack(), normal = e.AddBuiltinDevice(target, 4), master = e.MasterTrackId;
            int source = e.AddBuiltinDevice(master, 4), mod = Lfo(e, master), math = e.ModulatorAdd(master, 5);
            e.SetRoutingModInput(master, math, 10, mod);
            float sourceValue = e.DeviceParamMin(master, source, 0) + 0.5f * (e.DeviceParamMax(master, source, 0) - e.DeviceParamMin(master, source, 0));
            e.DeviceSetParam(master, source, 0, sourceValue);
            var paramRoute = new CvRouting(1, -1, source, -1, -1, 0, 0, target, normal, -1, -1, 0, 1, 2);
            int link = e.SetRoutingCv(master, 0, paramRoute); ulong identity = e.RoutingCvId(master, link); Tick(e);
            float expected = e.DeviceParamMin(target, normal, 0) + 0.75f * (e.DeviceParamMax(target, normal, 0) - e.DeviceParamMin(target, normal, 0));
            yield return (link == 0 && Math.Abs(e.DeviceGetParam(target, normal, 0) - expected) < 1e-4 && e.DeviceParamModulated(target, normal, 0)
                && e.ModulatorValue(master, math) == e.ModulatorValue(master, mod),
                "Master-owned parameter sources, modulation readback and stateful Math participate in processing");
            e.DeviceSetParam(target, normal, 0, 0); Tick(e);
            yield return (e.CvLinkBase(master, link) == 0,
                "editing a parameter driven by a Master-owned CV updates its stored modulation base");
            e.AddBuiltinDevice(master, 1); e.MoveDevice(master, source, 1); Tick(e);
            yield return (e.CvLinkSourceDevice(master, 0) == 1 && e.RoutingCvId(master, 0) == identity,
                "moving a Master source device remaps its parameter link without losing its identity");
            e.AddBuiltinDevice(target, 1); e.MoveDevice(target, normal, 1); Tick(e);
            yield return (e.CvLinkDevice(master, 0) == 1 && e.RoutingCvId(master, 0) == identity,
                "moving an ordinary target remaps a Master-owned link as well as ordinary owners");
            e.ClearUndoHistory(); int targetRack = e.GroupDevices(target, -1, 0, false, 1, 1); Tick(e);
            yield return (targetRack >= 0 && e.CvLinkPath(master, 0).TargetChain == 0 && e.CvLinkPath(master, 0).TargetSlot == 0
                && e.RackDevChainDeviceParamGet(target, targetRack, 0, 0, 0) == expected && e.Undo() && !e.CanUndo
                && e.CvLinkDevice(master, 0) == 1 && e.CvLinkPath(master, 0).TargetChain == -1,
                "grouping a target into a rack rewrites Master-owned CV references and undo restores the root address");
            e.ClearUndoHistory(); int sourceRack = e.GroupDevices(master, -1, 0, false, 1, 1); Tick(e);
            yield return (sourceRack >= 0 && e.CvLinkPath(master, 0).SourceChain == 0 && e.CvLinkPath(master, 0).SourceSlot == 0
                && e.DeviceGetParam(target, 1, 0) == expected && e.Undo() && !e.CanUndo
                && e.CvLinkSourceDevice(master, 0) == 1 && e.CvLinkPath(master, 0).SourceChain == -1,
                "grouping a Master source into its rack preserves real modulation and stable undo addresses");
            int rack = e.AddBuiltinDevice(master, 5), chain = e.RackDevAddChain(master, rack, 0);
            int child = e.RackDevAddChainDevice(master, rack, chain, 4);
            int nested = e.SetRoutingCv(target, 0, Route(Lfo(e, target), master, rack) with { TargetChain = chain, TargetSlot = child });
            Tick(e);
            yield return (nested == 0 && e.RackDevChainDeviceParamGet(master, rack, chain, child, 0) > 0,
                "a normal source drives an actual parameter inside a Master Audio Effect Rack");

            string bundle = Path.Combine(Path.GetTempPath(), "nota-master-cv-" + Guid.NewGuid().ToString("N"));
            try
            {
                var captureWarnings = new List<string>();
                var doc = ProjectService.Capture(e, new(120, 0, false, false), captureWarnings);
                yield return (doc.Tracks[0].CvLinks.Single().TargetTrack == -2 && doc.Master?.CvLinks?.Count == 1 && doc.Master.Modulators?.Count == 2,
                    "Master CV targets use a distinct document sentinel and Master-owned sources/links are captured");
                ProjectService.Save(doc, bundle, e); using var restored = new NotaEngine();
                var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored, bundle);
                restored.TryGetTrackInfo(0, out var info); Tick(restored);
                yield return (captureWarnings.Count == 0 && warnings.Count == 0 && restored.CvLinkCount(restored.MasterTrackId) == 1
                    && restored.CvLinkTargetTrack(info.Id, 0) == restored.MasterTrackId && restored.ModulatorCount(restored.MasterTrackId) == 2
                    && restored.RackDevChainDeviceParamGet(restored.MasterTrackId, rack, chain, child, 0) > 0
                    && Math.Abs(restored.DeviceGetParam(info.Id, 1, 0) - expected) < 1e-4,
                    "bundle reopen restores Master devices before cross-target links and resumes real modulation in both directions");
            }
            finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
            e.ClearUndoHistory();
            yield return (e.RemoveRoutingCv(master, identity) && !e.DeviceParamModulated(target, 1, 0) && e.DeviceGetParam(target, 1, 0) == 0
                && e.Undo() && !e.CanUndo && e.RoutingCvId(master, 0) == identity,
                "Master-owned CV disconnect restores base and undoes as one stable graph transaction");
        }
    }
}
