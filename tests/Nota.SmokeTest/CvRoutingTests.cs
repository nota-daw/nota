// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class CvRoutingTests
{
    private static void Tick(NotaEngine e) { var buffer = new float[512]; for (int i = 0; i < 4; ++i) e.RenderOffline(buffer, 256, 48000); }
    private static CvRouting Route(int mod, int track, int device) => new(0, mod, -1, -1, -1, -1, 0, track, device, -1, -1, 0, 1, 2);
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in MasterCvRoutingTests.Run()) yield return result;
        using (var e = new NotaEngine())
        {
            int owner = e.AddAudioTrack(), target = e.AddAudioTrack();
            int first = e.AddBuiltinDevice(target, 4), second = e.AddBuiltinDevice(target, 4);
            int lfo = e.ModulatorAdd(owner, 0); e.ModulatorSet(owner, lfo, 0, 3); e.ModulatorSet(owner, lfo, 1, 0);
            float baseValue = e.DeviceParamMin(target, first, 0); e.DeviceSetParam(target, first, 0, baseValue);
            var a = Route(lfo, target, first); e.ClearUndoHistory();
            int index = e.SetRoutingCv(owner, 0, a); ulong id = e.RoutingCvId(owner, index);
            Tick(e);
            yield return (index == 0 && id != 0 && e.DeviceGetParam(target, first, 0) > baseValue
                && e.Undo() && !e.CanUndo && e.CvLinkCount(owner) == 0 && e.DeviceGetParam(target, first, 0) == baseValue && e.Redo() && e.RoutingCvId(owner, 0) == id,
                "checked CV connect modulates the actual other-track target and undo/redo preserves stable link identity");
            e.ClearUndoHistory();
            yield return (e.SetRoutingCv(owner, 0, a) == 0 && !e.CanUndo
                && e.SetRoutingCv(owner, id, a with { SourceMod = 999 }) == -1
                && e.SetRoutingCv(owner, id, a with { TargetKind = 9 }) == -1
                && e.SetRoutingCv(owner, id, a with { TargetParam = 999 }) == -1
                && e.SetRoutingCv(owner, id, a with { Depth = float.NaN }) == -1 && !e.CanUndo,
                "duplicate CV add and invalid source/type/parameter/nonfinite reconnect leave routing and history unchanged");
            int b = e.SetRoutingCv(owner, 0, Route(lfo, target, second)); ulong otherId = e.RoutingCvId(owner, b);
            e.ClearUndoHistory();
            yield return (e.SetRoutingCv(owner, id, Route(lfo, target, second)) == -2 && !e.CanUndo && e.CvLinkCount(owner) == 2,
                "reconnecting onto an existing CV route preserves both old links without history");
            e.RemoveRoutingCv(owner, id); e.ClearUndoHistory();
            bool compacted = e.RoutingCvId(owner, 0) == otherId && !e.RemoveRoutingCv(owner, id) && !e.CanUndo;
            bool edited = e.SetRoutingCv(owner, otherId, Route(lfo, target, first) with { Depth = 0.25f, Mode = 2 }) == 0;
            Tick(e); bool modulated = e.DeviceGetParam(target, first, 0) > baseValue;
            bool undone = e.Undo();
            yield return (compacted && edited && modulated && undone && e.CvLinkDevice(owner, 0) == second
                && e.RoutingCvId(owner, 0) == otherId && e.DeviceGetParam(target, first, 0) == baseValue,
                "stable CV ids survive compaction; retarget undo restores the former parameter's actual base and the old route");
        }
        using (var e = new NotaEngine())
        {
            int track = e.AddAudioTrack(), source = e.ModulatorAdd(track, 0), math = e.ModulatorAdd(track, 5), scope = e.ModulatorAdd(track, 6);
            ulong identity = e.RoutingObjectId(track, -1, -1, 5, math); e.ClearUndoHistory();
            yield return (identity != 0 && e.SetRoutingModInput(track, math, 10, source)
                && e.ModulatorGet(track, math, 10) == source && e.Undo() && !e.CanUndo && e.ModulatorGet(track, math, 10) == -1
                && e.RoutingObjectId(track, -1, -1, 5, math) == identity && e.Redo(),
                "Math input connect is a snapshot-backed undo step and retains its modulator identity");
            e.ClearUndoHistory();
            yield return (!e.SetRoutingModInput(track, math, 10, math) && !e.SetRoutingModInput(track, scope, 11, source)
                && !e.SetRoutingModInput(track, math, 10, 999) && !e.CanUndo,
                "Math/Scope input validation rejects self, unavailable fields and missing sources without history");
            e.ModulatorSet(track, math, 10, -1);
            yield return (e.Undo() && e.ModulatorGet(track, math, 10) == source,
                "legacy Math input controls use the same undoable route state");
        }
        using (var e = new NotaEngine())
        {
            int owner = e.AddAudioTrack(), mod = e.ModulatorAdd(owner, 0), target = e.AddInstrumentRackTrack();
            e.ModulatorSet(owner, mod, 0, 3); e.ModulatorSet(owner, mod, 1, 0);
            int before = e.RackAddChain(target, 0), outer = e.RackAddChain(target, 4);
            int host = RackMacroMapping.NestedRackBase - outer, pad = e.RackDevAddChain(target, host, 0);
            int effect = e.RackDevAddChainDevice(target, host, pad, 4);
            e.RackDevAddChainDevice(target, host, pad, 1);
            var route = Route(mod, target, host) with { TargetChain = pad, TargetSlot = effect };
            int link = e.SetRoutingCv(owner, 0, route); ulong id = e.RoutingCvId(owner, link); Tick(e);
            float initial = e.RackDevChainDeviceParamGet(target, host, pad, effect, 0);
            e.RackRemoveChain(target, before); int shiftedHost = RackMacroMapping.NestedRackBase; Tick(e);
            bool followsOuter = e.CvLinkDevice(owner, link) == shiftedHost && e.CvLinkPath(owner, link).TargetChain == pad;
            e.RackDevMoveChainDevice(target, shiftedHost, pad, 0, 1); Tick(e);
            yield return (link == 0 && initial > e.RackDevChainDeviceParamMin(target, shiftedHost, pad, 1, 0)
                && followsOuter && e.CvLinkPath(owner, link).TargetSlot == 1 && e.RoutingCvId(owner, link) == id,
                "nested Drum Rack CV uses stable outer/pad ids and follows outer deletion and inner device reorder");
            string bundle = Path.Combine(Path.GetTempPath(), "nota-deep-cv-" + Guid.NewGuid().ToString("N"));
            try
            {
                var dto = ProjectService.Capture(e, new TransportState(120, 0, false, false), new List<string>());
                ProjectService.Save(dto, bundle, e); using var restored = new NotaEngine();
                var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored, bundle);
                restored.TryGetTrackInfo(0, out var info); int restoredOwner = info.Id;
                restored.TryGetTrackInfo(1, out var targetInfo); Tick(restored);
                yield return (warnings.Count == 0 && restored.CvLinkCount(restoredOwner) == 1
                    && restored.CvLinkDevice(restoredOwner, 0) == shiftedHost && restored.CvLinkPath(restoredOwner, 0).TargetSlot == 1
                    && restored.RackDevChainDeviceParamGet(targetInfo.Id, shiftedHost, pad, 1, 0)
                        > restored.RackDevChainDeviceParamMin(targetInfo.Id, shiftedHost, pad, 1, 0),
                    "deep CV addresses round-trip through existing document-index and rack-chain persistence");
            }
            finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
        }
        using (var e = new NotaEngine())
        {
            int owner = e.AddInstrumentRackTrack(), outer = e.RackAddChain(owner, 4);
            int host = RackMacroMapping.NestedRackBase - outer, pad = e.RackDevAddChain(owner, host, 0);
            int source = e.RackDevAddChainDevice(owner, host, pad, 4); e.RackDevAddChainDevice(owner, host, pad, 1);
            int target = e.AddAudioTrack(), effect = e.AddBuiltinDevice(target, 4);
            float min = e.RackDevChainDeviceParamMin(owner, host, pad, source, 0), max = e.RackDevChainDeviceParamMax(owner, host, pad, source, 0);
            e.RackDevChainDeviceParamSet(owner, host, pad, source, 0, min + 0.75f * (max - min));
            var route = new CvRouting(1, -1, host, pad, source, 0, 0, target, effect, -1, -1, 0, 1, 2);
            int link = e.SetRoutingCv(owner, 0, route); ulong id = e.RoutingCvId(owner, link); Tick(e);
            float expected = e.DeviceParamMin(target, effect, 0) + 0.875f * (e.DeviceParamMax(target, effect, 0) - e.DeviceParamMin(target, effect, 0));
            bool driven = Math.Abs(e.DeviceGetParam(target, effect, 0) - expected) < 1e-4;
            e.RackDevMoveChainDevice(owner, host, pad, source, 1); Tick(e);
            yield return (link == 0 && driven && e.CvLinkPath(owner, link).SourceSlot == 1
                && Math.Abs(e.DeviceGetParam(target, effect, 0) - expected) < 1e-4,
                "a checked nested effect-parameter CV source drives the real target and follows its own device reorder");
            int color = e.AddBuiltinDevice(owner, 27); e.ClearUndoHistory();
            yield return (e.SetRoutingCv(owner, id, route with { SourceSlot = 1, SourceParam = 999 }) == -1
                && e.SetRoutingCv(owner, id, route with { SourceDevice = color, SourceChain = -1, SourceSlot = -1, SourceParam = 28 }) == -1
                && e.SetRoutingCv(owner, id, route with { SourceSlot = 1, TargetTrack = owner, TargetDevice = host,
                    TargetChain = pad, TargetSlot = 1 }) == -1 && !e.CanUndo && e.RoutingCvId(owner, link) == id,
                "checked parameter sources reject invalid parameters, latency configuration and self-feedback without replacing the route");
        }
    }
}
