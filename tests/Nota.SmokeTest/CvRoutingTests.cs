// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
        foreach (var result in ModulationPersistenceTests.Run()) yield return result;
        foreach (var result in CheckedModulatorInputs()) yield return result;
        foreach (var result in CheckedParameterRoutes()) yield return result;
        foreach (var result in TopologyAndPorts()) yield return result;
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

    private static IEnumerable<(bool, string)> CheckedParameterRoutes()
    {
        using var engine = new Nota.Engine.Engine();
        var owner = engine.Tracks.AddAudio().Modulation;
        var source = owner.GetEndpoint(owner.AddId(ModulatorKind.Lfo));
        var sourceIdentity = new CvEndpointIdentity(source.TrackIdentity, source.Identity);
        var target = engine.Tracks.AddAudio();
        int first = target.Devices.AddAudioEffectIndex(4);
        int second = target.Devices.AddAudioEffectIndex(4);
        CvEndpointIdentity Target(int index) => new(target.GetRoutingObjectId(-1, -1, 4, -1),
            target.GetRoutingObjectId(-1, -1, 1, index));

        var route = Route(source.Id, target, first);
        var to = Target(first);
        bool created = owner.EditCvRoute(0, route, sourceIdentity, to) == CvRouteStatus.Changed;
        var info = owner.GetCvRoute(0);
        yield return (created && info is { Identity: > 0 } && info.Value.Route == route
            && owner.ReadCvRoute(info.Value.Identity) == route && owner.GetCvRoute(1) is null,
            "checked parameter routes expose the stable ID and complete route in one read");
        if (info is not { } link) yield break;

        engine.History.Clear();
        yield return (owner.EditCvRoute(0, route, sourceIdentity, to) == CvRouteStatus.Unchanged
            && owner.EditCvRoute(0, route, sourceIdentity with { Object = 0 }, to) == CvRouteStatus.Stale
            && owner.CvLinkCount == 1 && !engine.History.CanUndo,
            "duplicate parameter connections and stale sources leave routing and history unchanged");

        target.Devices.MoveAudioEffect(first, second);
        engine.History.Clear();
        yield return (owner.EditCvRoute(0, route, sourceIdentity, to) == CvRouteStatus.Stale
            && owner.GetCvRoute(0)?.Route.TargetDevice == second && !engine.History.CanUndo,
            "a parameter address captured before reordering cannot connect to the replacement at that index");

        var before = route with { TargetDevice = second };
        var after = route with { Depth = 0.25f };
        var destination = Target(first);
        owner.SetCvLinkDepth(0, 0.5f);
        engine.History.Clear();
        yield return (owner.EditCvRoute(link.Identity, after, sourceIdentity, destination, before) == CvRouteStatus.Stale
            && owner.ReadCvRoute(link.Identity) == (before with { Depth = 0.5f }) && !engine.History.CanUndo,
            "a cable editor with stale settings cannot overwrite a more recent edit");
        yield return (owner.EditCvRoute(link.Identity, after, sourceIdentity, destination, owner.ReadCvRoute(link.Identity))
                == CvRouteStatus.Changed
            && owner.ReadCvRoute(link.Identity) == after && engine.History.Undo() && !engine.History.CanUndo
            && owner.ReadCvRoute(link.Identity) == (before with { Depth = 0.5f }),
            "a checked reconnection retains the stable ID and writes a single undo step");

        owner.EditCvRoute(0, route, sourceIdentity, destination);
        ulong remaining = owner.GetRoutingCvId(1);
        owner.RemoveRoutingCv(link.Identity);
        engine.History.Clear();
        yield return (remaining != 0 && owner.GetRoutingCvId(0) == remaining
            && !owner.SetRoutingCvDepth(link.Identity, 0) && !owner.SetRoutingCvMode(link.Identity, 2)
            && !owner.RemoveRoutingCv(link.Identity) && owner.ReadCvRoute(remaining) == route
            && owner.SetRoutingCvDepth(remaining, 0.3f) && owner.SetRoutingCvMode(remaining, 2)
            && owner.ReadCvRoute(remaining) == (route with { Depth = 0.3f, Mode = 2 }) && !engine.History.CanUndo,
            "live cable settings and deletion address the stable ID after another cable's index disappears");
    }

    private static IEnumerable<(bool, string)> TopologyAndPorts()
    {
        using var e = new Nota.Engine.Engine();
        var source = e.Tracks.AddAudio().Modulation;
        int macroId = source.AddId(ModulatorKind.Macro);
        var macro = source.GetEndpoint(macroId);
        var scope = source.GetEndpoint(source.AddId(ModulatorKind.Scope));
        source.EditInput(scope, ModulatorInput.A, ModulatorEndpoint.Disconnected, macro);
        for (int i = 0; i < 17; i++) source.AddId(ModulatorKind.Lfo);

        var master = e.Tracks.Master;
        int filter = master.Devices.AddAudioEffectIndex(7);
        int color = master.Devices.AddAudioEffectIndex(27);
        var to = new CvEndpointIdentity(master.GetRoutingObjectId(-1, -1, 4, -1), master.GetRoutingObjectId(-1, -1, 1, filter));
        var from = new CvEndpointIdentity(macro.TrackIdentity, macro.Identity);
        var port = new CvPortAddress(master.Id, -1, -1, CvObjectKind.AudioEffect, filter, 0, to);
        var ports = e.Tracks.ReadCvParameterPorts(port);
        var config = port with { Slot = color, Parameter = 28, Identity = to with { Object = master.GetRoutingObjectId(-1, -1, 1, color) } };
        e.History.Clear();
        yield return (ports.Length == 27 && ports[0] == (CvParameterPort.Input | CvParameterPort.Output)
            && ports[26] == CvParameterPort.None && e.Tracks.ReadCvParameterPort(config) == CvParameterPort.None
            && source.EditCvRoute(0, Route(macroId, master, filter) with { TargetParam = 26 }, from, to) == CvRouteStatus.Invalid
            && !e.History.CanUndo, "CV capability reads and checked creation agree that view and configuration parameters have no ports");

        bool created = source.EditCvRoute(0, Route(macroId, master, filter), from, to) == CvRouteStatus.Changed;
        var before = e.Tracks.ReadCvTopology();
        var observed = before.Links.Single();
        var scopeNode = before.Modulators.Single(n => n.Endpoint == scope);
        master.Devices.MoveAudioEffect(filter, color);
        source.RemoveById(macroId);
        e.History.Undo(); // restore the modulator and link, leaving the effect at its new slot
        var after = e.Tracks.ReadCvTopology();
        yield return (created && before.Modulators.Count == 19 && scopeNode.HasInputA && !scopeNode.HasInputB
            && scopeNode.InputA == macro && observed.Target == port && observed.Source.Identity == from
            && after.Links.Single() == (observed with { Target = port with { Slot = color } })
            && e.Tracks.ReadCvParameterPort(port) == CvParameterPort.None,
            "one CV topology read includes Master and Math/Scope ports, preserves stable routes after reordering, and expires former addresses");

        var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int chain = rack.Rack.AddChain(0);
        int midi = rack.Rack.AddChainMidi(chain, 1);
        var midiIdentity = new CvEndpointIdentity(rack.GetRoutingObjectId(-1, -1, 4, -1),
            rack.GetRoutingObjectId(-1, chain, 2, midi));
        var midiRoute = Route(macroId, rack, -1) with
        { TargetKind = 2, TargetChain = chain, TargetSlot = RackMapping.MidiDeviceAddress(midi) };
        bool patched = source.EditCvRoute(0, midiRoute, from, midiIdentity) == CvRouteStatus.Changed;
        var nestedMidi = new CvPortAddress(rack.Id, -1, chain, CvObjectKind.MidiEffect, midi, 0, midiIdentity);
        yield return (patched && e.Tracks.ReadCvParameterPort(nestedMidi) == CvParameterPort.Input
            && e.Tracks.ReadCvTopology().Links.Any(link => link.Target == nestedMidi),
            "a nested MIDI effect has the same typed CV port in the picker, checked edit and topology");
    }

    private static IEnumerable<(bool, string)> CheckedModulatorInputs()
    {
        using var engine = new Nota.Engine.Engine();
        var mods = engine.Tracks.AddAudio().Modulation;
        var math = mods.GetEndpoint(mods.AddId(ModulatorKind.Math));
        var scope = mods.GetEndpoint(mods.AddId(ModulatorKind.Scope));
        var source = mods.GetEndpoint(mods.AddId(ModulatorKind.Macro));
        var empty = ModulatorEndpoint.Disconnected;

        engine.History.Clear();
        yield return (mods.EditInput(math, ModulatorInput.A, empty, source) == ModulatorInputResult.Changed
            && mods.ReadInput(math.Id, ModulatorInput.A) == source
            && mods.EditInput(math, ModulatorInput.A, source, source) == ModulatorInputResult.Unchanged
            && engine.History.Undo() && !engine.History.CanUndo
            && mods.ReadInput(math.Id, ModulatorInput.A) == empty && engine.History.Redo(),
            "checked Math input edit and duplicate request produce one undo step");

        engine.History.Clear();
        yield return (mods.EditInput(math, ModulatorInput.A, empty, empty) == ModulatorInputResult.Stale
            && mods.EditInput(math, ModulatorInput.A, source, math) == ModulatorInputResult.Invalid
            && mods.EditInput(scope, ModulatorInput.B, empty, source) == ModulatorInputResult.Invalid
            && mods.ReadInput(math.Id, ModulatorInput.A) == source && !engine.History.CanUndo,
            "stale cable edits and invalid Math/Scope ports preserve the live patch and history");

        mods.RemoveById(source.Id);
        var missing = mods.ReadInput(math.Id, ModulatorInput.A);
        engine.History.Clear();
        yield return (missing == (source with { Identity = 0 })
            && mods.EditInput(scope, ModulatorInput.A, empty, missing) == ModulatorInputResult.Stale
            && mods.EditInput(math, ModulatorInput.A, missing, empty) == ModulatorInputResult.Changed
            && engine.History.Undo() && !engine.History.CanUndo
            && mods.ReadInput(math.Id, ModulatorInput.A) == missing,
            "a dangling input can be cleared and restored but cannot be assigned as a source");

        var removed = mods.GetEndpoint(mods.AddId(ModulatorKind.Macro));
        engine.History.Undo();
        var replacement = mods.GetEndpoint(mods.AddId(ModulatorKind.Scope));
        engine.History.Clear();
        yield return (replacement.Id == removed.Id && replacement.Identity != removed.Identity
            && mods.EditInput(scope, ModulatorInput.A, empty, removed) == ModulatorInputResult.Stale
            && mods.EditInput(removed, ModulatorInput.A, empty, scope) == ModulatorInputResult.Stale
            && mods.ReadInput(scope.Id, ModulatorInput.A) == empty && !engine.History.CanUndo,
            "reused modulator IDs cannot satisfy stale source or target identities");

        yield return (mods.EditInput(scope with { TrackIdentity = 0 }, ModulatorInput.A, empty, math) == ModulatorInputResult.Stale
            && mods.EditInput(scope, ModulatorInput.A, empty, math with { TrackIdentity = 0 }) == ModulatorInputResult.Stale
            && !engine.History.CanUndo, "checked input edits require the observed track boundary identity");
    }
}
