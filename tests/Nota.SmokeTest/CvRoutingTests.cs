// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class CvRoutingTests
{
    private static void Tick(Nota.Engine.Engine e)
    {
        var buffer = new float[512];
        for (int i = 0; i < 4; ++i) e.RenderOffline(buffer, 256, 48000);
    }

    private static CvRoute Route(int mod, Track track, int device) =>
        new(0, mod, -1, -1, -1, -1, 0, track.Id, device, -1, -1, 0, 1, 2);

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in MasterCvRoutingTests.Run()) yield return result;
        using (var e = new Nota.Engine.Engine())
        {
            var owner = e.Tracks.AddAudio();
            var target = e.Tracks.AddAudio();
            int first = target.Devices.AddAudioEffectIndex(4);
            int second = target.Devices.AddAudioEffectIndex(4);
            int lfo = owner.Modulation.AddId((ModulatorKind)0);
            owner.Modulation.SetFieldById(lfo, 0, 3);
            owner.Modulation.SetFieldById(lfo, 1, 0);
            float baseValue = target.Devices.GetAudioEffectParameterMin(first, 0);
            target.Devices.SetAudioEffectParameter(first, 0, baseValue);
            var a = Route(lfo, target, first);
            e.History.Clear();
            int index = owner.Modulation.SetCvRoute(0, a);
            ulong id = owner.Modulation.GetRoutingCvId(index);
            Tick(e);
            yield return (index == 0 && id != 0 && target.Devices.GetAudioEffectParameter(first, 0) > baseValue
                && e.History.Undo() && !e.History.CanUndo && owner.Modulation.CvLinkCount == 0
                && target.Devices.GetAudioEffectParameter(first, 0) == baseValue
                && e.History.Redo() && owner.Modulation.GetRoutingCvId(0) == id,
                "checked CV connect modulates the actual other-track target and undo/redo preserves stable link identity");
            e.History.Clear();
            yield return (owner.Modulation.SetCvRoute(0, a) == 0 && !e.History.CanUndo
                && owner.Modulation.SetCvRoute(id, a with { SourceMod = 999 }) == -1
                && owner.Modulation.SetCvRoute(id, a with { TargetKind = 9 }) == -1
                && owner.Modulation.SetCvRoute(id, a with { TargetParam = 999 }) == -1
                && owner.Modulation.SetCvRoute(id, a with { Depth = float.NaN }) == -1 && !e.History.CanUndo,
                "duplicate CV add and invalid source/type/parameter/nonfinite reconnect leave routing and history unchanged");
            int b = owner.Modulation.SetCvRoute(0, Route(lfo, target, second));
            ulong otherId = owner.Modulation.GetRoutingCvId(b);
            e.History.Clear();
            yield return (owner.Modulation.SetCvRoute(id, Route(lfo, target, second)) == -2 && !e.History.CanUndo
                && owner.Modulation.CvLinkCount == 2,
                "reconnecting onto an existing CV route preserves both old links without history");
            owner.Modulation.RemoveRoutingCv(id);
            e.History.Clear();
            bool compacted = owner.Modulation.GetRoutingCvId(0) == otherId && !owner.Modulation.RemoveRoutingCv(id)
                && !e.History.CanUndo;
            bool edited = owner.Modulation.SetCvRoute(otherId, Route(lfo, target, first) with { Depth = 0.25f, Mode = 2 }) == 0;
            Tick(e);
            bool modulated = target.Devices.GetAudioEffectParameter(first, 0) > baseValue;
            bool undone = e.History.Undo();
            yield return (compacted && edited && modulated && undone && owner.Modulation.GetCvLinkDevice(0) == second
                && owner.Modulation.GetRoutingCvId(0) == otherId
                && target.Devices.GetAudioEffectParameter(first, 0) == baseValue,
                "stable CV ids survive compaction; retarget undo restores the former parameter's actual base and the old route");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var track = e.Tracks.AddAudio();
            int source = track.Modulation.AddId((ModulatorKind)0);
            int math = track.Modulation.AddId((ModulatorKind)5);
            int scope = track.Modulation.AddId((ModulatorKind)6);
            ulong identity = track.GetRoutingObjectId(-1, -1, 5, math);
            e.History.Clear();
            yield return (identity != 0 && track.Modulation.SetModulatorInput(math, 10, source)
                && track.Modulation.ReadFieldById(math, 10) == source && e.History.Undo() && !e.History.CanUndo
                && track.Modulation.ReadFieldById(math, 10) == -1
                && track.GetRoutingObjectId(-1, -1, 5, math) == identity && e.History.Redo(),
                "Math input connect is a snapshot-backed undo step and retains its modulator identity");
            e.History.Clear();
            yield return (!track.Modulation.SetModulatorInput(math, 10, math)
                && !track.Modulation.SetModulatorInput(scope, 11, source)
                && !track.Modulation.SetModulatorInput(math, 10, 999) && !e.History.CanUndo,
                "Math/Scope input validation rejects self, unavailable fields and missing sources without history");
            track.Modulation.SetFieldById(math, 10, -1);
            yield return (e.History.Undo() && track.Modulation.ReadFieldById(math, 10) == source,
                "legacy Math input controls use the same undoable route state");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var owner = e.Tracks.AddAudio();
            int mod = owner.Modulation.AddId((ModulatorKind)0);
            var target = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            owner.Modulation.SetFieldById(mod, 0, 3);
            owner.Modulation.SetFieldById(mod, 1, 0);
            int before = target.Rack.AddChain(0);
            int outer = target.Rack.AddChain(4);
            int host = InstrumentRack.NestedRackAddress(outer);
            var nested = target.Rack.NestedRack(outer);
            int pad = nested.AddChain(0);
            int effect = nested.AddAudioEffect(pad, 4);
            nested.AddAudioEffect(pad, 1);
            var route = Route(mod, target, host) with { TargetChain = pad, TargetSlot = effect };
            int link = owner.Modulation.SetCvRoute(0, route);
            ulong id = owner.Modulation.GetRoutingCvId(link);
            Tick(e);
            float initial = nested.GetChainDeviceParameter(pad, effect, 0);
            target.Rack.RemoveChain(before);
            int shiftedHost = InstrumentRack.NestedRackBase;
            var shiftedNested = target.Rack.NestedRack(0);
            Tick(e);
            bool followsOuter = owner.Modulation.GetCvLinkDevice(link) == shiftedHost
                && owner.Modulation.GetCvLinkPath(link).TargetChain == pad;
            shiftedNested.MoveChainDevice(pad, 0, 1);
            Tick(e);
            yield return (link == 0 && initial > shiftedNested.GetChainDeviceParameterMin(pad, 1, 0)
                && followsOuter && owner.Modulation.GetCvLinkPath(link).TargetSlot == 1
                && owner.Modulation.GetRoutingCvId(link) == id,
                "nested Drum Rack CV uses stable outer/pad ids and follows outer deletion and inner device reorder");
            string bundle = Path.Combine(Path.GetTempPath(), "nota-deep-cv-" + Guid.NewGuid().ToString("N"));
            try
            {
                var dto = ProjectService.Capture(e.Project(), new TransportState(120, 0, false, false), new List<string>());
                ProjectService.Save(dto, bundle, e.Audio);
                using var restored = new Nota.Engine.Engine();
                var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
                var restoredOwner = restored.Tracks.At(0)!;
                var restoredTarget = restored.Tracks.At(1)!;
                var restoredNested = restoredTarget.Rack.NestedRack(0);
                Tick(restored);
                yield return (warnings.Count == 0 && restoredOwner.Modulation.CvLinkCount == 1
                    && restoredOwner.Modulation.GetCvLinkDevice(0) == shiftedHost
                    && restoredOwner.Modulation.GetCvLinkPath(0).TargetSlot == 1
                    && restoredNested.GetChainDeviceParameter(pad, 1, 0)
                        > restoredNested.GetChainDeviceParameterMin(pad, 1, 0),
                    "deep CV addresses round-trip through existing document-index and rack-chain persistence");
            }
            finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
        }
        using (var e = new Nota.Engine.Engine())
        {
            var owner = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int outer = owner.Rack.AddChain(4);
            int host = InstrumentRack.NestedRackAddress(outer);
            var nested = owner.Rack.NestedRack(outer);
            int pad = nested.AddChain(0);
            int source = nested.AddAudioEffect(pad, 4);
            nested.AddAudioEffect(pad, 1);
            var target = e.Tracks.AddAudio();
            int effect = target.Devices.AddAudioEffectIndex(4);
            float min = nested.GetChainDeviceParameterMin(pad, source, 0);
            float max = nested.GetChainDeviceParameterMax(pad, source, 0);
            nested.SetChainDeviceParameter(pad, source, 0, min + 0.75f * (max - min));
            var route = new CvRoute(1, -1, host, pad, source, 0, 0, target.Id, effect, -1, -1, 0, 1, 2);
            int link = owner.Modulation.SetCvRoute(0, route);
            ulong id = owner.Modulation.GetRoutingCvId(link);
            Tick(e);
            float expected = target.Devices.GetAudioEffectParameterMin(effect, 0)
                + 0.875f * (target.Devices.GetAudioEffectParameterMax(effect, 0) - target.Devices.GetAudioEffectParameterMin(effect, 0));
            bool driven = Math.Abs(target.Devices.GetAudioEffectParameter(effect, 0) - expected) < 1e-4;
            nested.MoveChainDevice(pad, source, 1);
            Tick(e);
            yield return (link == 0 && driven && owner.Modulation.GetCvLinkPath(link).SourceSlot == 1
                && Math.Abs(target.Devices.GetAudioEffectParameter(effect, 0) - expected) < 1e-4,
                "a checked nested effect-parameter CV source drives the real target and follows its own device reorder");
            int color = owner.Devices.AddAudioEffectIndex(27);
            e.History.Clear();
            yield return (owner.Modulation.SetCvRoute(id, route with { SourceSlot = 1, SourceParam = 999 }) == -1
                && owner.Modulation.SetCvRoute(id, route with { SourceDevice = color, SourceChain = -1, SourceSlot = -1, SourceParam = 28 }) == -1
                && owner.Modulation.SetCvRoute(id, route with { SourceSlot = 1, TargetTrack = owner.Id, TargetDevice = host,
                    TargetChain = pad, TargetSlot = 1 }) == -1
                && !e.History.CanUndo && owner.Modulation.GetRoutingCvId(link) == id,
                "checked parameter sources reject invalid parameters, latency configuration and self-feedback without replacing the route");
        }
    }
}
