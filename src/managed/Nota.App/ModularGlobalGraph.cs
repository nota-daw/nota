// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// A projection of real engine paths, independent of canvas positions. Addresses retain the
// owning track and rack context; a Global node must never borrow the selected track's slot.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Midi;
using Nota.Engine;
using PortKind = Nota.App.ModularView.PortKind;

namespace Nota.App;

internal enum GlobalNodeKind { Instrument, AudioEffect, MidiEffect, Chain, Input, Output, RackOutput, Modulator, Endpoint }
internal enum GlobalRouteKind { Fixed, Main, Send, Midi, Sidechain, Cv, Hardware, Monitor }
internal readonly record struct GlobalAddress(int Track, int Rack, int Chain, GlobalNodeKind Kind, int Slot)
{
    public string DocumentPath => $"{Track}/{Rack}/{Chain}/{(int)Kind}/{Slot}";
}
internal sealed record GlobalPort(string Key, string Label, PortKind Signal, bool Output, GlobalRouteKind Purpose, int Parameter = -1);
internal sealed class GlobalNode(string key, string title, string owner, GlobalAddress address, int column, int row)
{
    public string Key { get; } = key;
    public ulong ObjectId { get; init; } = 0;
    public ulong TrackId { get; init; } = 0;
    public string Title { get; } = title;
    public string Owner { get; } = owner;
    public GlobalAddress Address { get; } = address;
    public int Column { get; set; } = column;
    public int Row { get; } = row;
    public bool Bypassed { get; set; }
    public string Detail { get; set; } = "";
    public string PersistenceSuffix { get; set; } = "";
    public bool Missing { get; set; }
    public bool IsRackInput { get; set; }
    public GlobalNode? OutputMeterOwner { get; set; }
    public ModulatorEndpoint ModEndpoint => new(Address.Track, Address.Slot, ObjectId, TrackId);
    public ModulatorEndpoint InputA { get; set; }
    public ModulatorEndpoint InputB { get; set; }
    public List<GlobalPort> Ports { get; } = new();
    public GlobalNode Port(string key, PortKind signal, bool output, GlobalRouteKind purpose = GlobalRouteKind.Fixed, string? label = null, int parameter = -1)
    {
        int index = Ports.FindIndex(p => p.Key == key && p.Output == output);
        if (index < 0)
            Ports.Add(new(key, label ?? (signal == PortKind.Audio ? Loc.T("modular.global_audio_pair") : signal == PortKind.Midi ? Loc.T("modular.global_midi") : "CV"), signal, output, purpose, parameter));
        else if (purpose != GlobalRouteKind.Fixed)
            Ports[index] = Ports[index] with { Purpose = purpose, Label = label ?? Ports[index].Label, Parameter = parameter };
        return this;
    }
}
internal sealed record GlobalEdge(GlobalNode From, string FromPort, GlobalNode To, string ToPort, GlobalRouteKind Kind,
    int RouteIndex = -1, int SourcePart = -1, bool TapPre = false, float Level = 1, ModulatorInput? ModInput = null, ulong Identity = 0, int Parameter = -1,
    ulong OnCable = 0, int OnCableTrack = -1)   // a cable that drives the depth of another
{
    public bool Editable => Kind is GlobalRouteKind.Main or GlobalRouteKind.Send or GlobalRouteKind.Midi or GlobalRouteKind.Sidechain or GlobalRouteKind.Cv;
}

internal sealed class ModularGlobalGraph
{
    public List<GlobalNode> Nodes { get; } = new();
    public List<GlobalEdge> Edges { get; } = new();
    private readonly TrackCollection _tracks;
    private readonly MidiIo _midi;
    private readonly Dictionary<int, GlobalNode> _inputs = new(), _outputs = new(), _midiOutputs = new();
    private readonly Dictionary<GlobalAddress, GlobalNode> _addressed = new();
    private readonly Dictionary<(int Track, int Part), GlobalNode> _partPre = new(), _partPost = new();
    private readonly Dictionary<int, GlobalNode> _instrumentAudio = new();
    private readonly List<(GlobalNode From, GlobalNode To)> _layoutDependencies = new();
    private int _row;
    private ModularGlobalGraph(TrackCollection tracks, MidiIo midi)
    {
        _tracks = tracks;
        _midi = midi;
    }
    private Track? TrackOf(int id) => id == _tracks.Master.Id ? _tracks.Master : _tracks.FindById(id);

    public static ModularGlobalGraph Build(TrackCollection collection, MidiIo midi)
    {
        var graph = new ModularGlobalGraph(collection, midi);
        var cv = collection.ReadCvTopology();
        var modulators = cv.Modulators.ToLookup(mod => mod.Endpoint.TrackId);
        var tracks = new List<(Track Track, TrackSnapshot Snapshot)>();
        for (int i = 0; i < collection.Count; i++)
            if (collection.At(i) is { } track && track.TryGetSnapshot(out var t)) tracks.Add((track, t));
        foreach (var (track, t) in tracks) graph.AddTrack(track, t.Kind, false, modulators[track.Id]);
        var master = collection.Master;
        graph.AddTrack(master, TrackKind.Audio, true, modulators[master.Id]);
        graph.Routes(tracks, master);
        graph.AddCvRoutes(cv);
        graph.AddHardwareRoutes();
        graph.LayoutColumns();
        return graph;
    }

    // Display-only values (rack selector/mix/gain and cable level) are refreshed
    // without replacing controls. All endpoint identities, ownership and port
    // shapes take part in the exact comparison; no hash can hide a changed route.
    public bool HasSameTopologyAs(ModularGlobalGraph other)
    {
        if (Nodes.Count != other.Nodes.Count || Edges.Count != other.Edges.Count) return false;
        for (int i = 0; i < Nodes.Count; ++i)
        {
            var a = Nodes[i]; var b = other.Nodes[i];
            if (a.Key != b.Key || a.ObjectId != b.ObjectId || a.TrackId != b.TrackId || a.Address != b.Address
                || a.Title != b.Title || a.Owner != b.Owner || a.Bypassed != b.Bypassed || a.Missing != b.Missing
                || !a.Ports.SequenceEqual(b.Ports)) return false;
        }
        for (int i = 0; i < Edges.Count; ++i)
        {
            if (!SameRoute(Edges[i], other.Edges[i])) return false;
        }
        return true;
    }

    private static bool SameRoute(GlobalEdge a, GlobalEdge b) => !(a.From.Key != b.From.Key || a.To.Key != b.To.Key || a.FromPort != b.FromPort || a.ToPort != b.ToPort
                || a.Kind != b.Kind || a.RouteIndex != b.RouteIndex || a.SourcePart != b.SourcePart || a.TapPre != b.TapPre
                || a.ModInput != b.ModInput || a.Identity != b.Identity || a.Parameter != b.Parameter
                || a.OnCable != b.OnCable || a.OnCableTrack != b.OnCableTrack);

    private GlobalNode Node(GlobalAddress a, string name, string owner, int column, int row, string suffix = "",
        string? runtimeKey = null, CvEndpointIdentity? endpoint = null)
    {
        var tr = endpoint is null ? TrackOf(a.Track) : null;
        ulong id = endpoint?.Object ?? (tr is null ? 0
            : a.Kind is GlobalNodeKind.Input or GlobalNodeKind.Output ? tr.GetRoutingObjectId(-1, -1, 4, -1)
            : (int)a.Kind <= 3 ? tr.GetRoutingObjectId(a.Rack, a.Chain, (int)a.Kind, a.Slot) : 0);
        string key = runtimeKey ?? (id > 0 ? $"g:{a.Track}:{(int)a.Kind}:{id}{suffix}" : $"g:{a.DocumentPath}{suffix}");
        var node = new GlobalNode(key, name, owner, a, column, row)
        { ObjectId = id, TrackId = endpoint?.Track ?? tr?.GetRoutingObjectId(-1, -1, 4, -1) ?? 0 };
        node.PersistenceSuffix = suffix;
        Nodes.Add(node);
        if (suffix.Length == 0) _addressed[a] = node;
        return node;
    }
    private void Link(GlobalNode from, string fromPort, GlobalNode to, string toPort, GlobalRouteKind kind = GlobalRouteKind.Fixed,
        int index = -1, int part = -1, bool pre = false, float level = 1)
        => Edges.Add(new(from, fromPort, to, toPort, kind, index, part, pre, level));

    private void AddTrack(Track track, TrackKind trackKind, bool master, IEnumerable<CvTopologyModulator> modulators)
    {
        int t = track.Id, row = _row, x = 0;
        bool isInstrument = !master && trackKind == TrackKind.Instrument;
        string owner = master ? Loc.T("common.master") : track.Name;
        if (owner.Length == 0) owner = Loc.F("common.track_n", t);
        string inputName = master || trackKind is TrackKind.Group or TrackKind.Return ? Loc.T("modular.tracks_in")
            : isInstrument ? Loc.T("modular.global_midi_source") : Loc.T("modular.audio_in");
        var input = Node(new(t, -1, -1, GlobalNodeKind.Input, -1), inputName, owner, x++, row);
        input.Port(isInstrument ? "midi" : "audio", isInstrument ? PortKind.Midi : PortKind.Audio, true);
        if (isInstrument) input.Port("midi", PortKind.Midi, false, GlobalRouteKind.Hardware);
        else input.Port("audio", PortKind.Audio, false, GlobalRouteKind.Main);
        _inputs[t] = input;
        GlobalNode prev = input;
        string prevPort = isInstrument ? "midi" : "audio";
        var devices = track.Devices;
        if (isInstrument)
        {
            for (int i = 0; i < devices.MidiEffectCount; i++)
            {
                var pair = Device(new(t, -1, -1, GlobalNodeKind.MidiEffect, i), devices.GetMidiEffectName(i), owner,
                    devices.GetMidiEffectKind(i), ref x, row, devices.IsMidiEffectBypassed(i));
                Link(prev, prevPort, pair.In, "midi"); prev = pair.Out; prevPort = "midi";
            }
            _midiOutputs[t] = prev;
            prev.Port("midi", PortKind.Midi, true, GlobalRouteKind.Midi);
            var instrument = Device(new(t, -1, -1, GlobalNodeKind.Instrument, -1), devices.GetAudioEffectName(-1), owner,
                devices.InstrumentKind, ref x, row, devices.IsAudioEffectBypassed(-1));
            Link(prev, "midi", instrument.In, "midi"); prev = instrument.Out; prevPort = "audio";
            _instrumentAudio[t] = instrument.Out;
            // The legacy internal MIDI source bypasses the receiving track's MIDI effects.
            instrument.In.Port("midi_in", PortKind.Midi, false, GlobalRouteKind.Midi, Loc.T("modular.midi_in"));
        }
        for (int i = 0; i < devices.AudioEffectCount; i++)
        {
            var pair = Device(new(t, -1, -1, GlobalNodeKind.AudioEffect, i), devices.GetAudioEffectName(i), owner,
                devices.GetAudioEffectBuiltinKind(i), ref x, row, devices.IsAudioEffectBypassed(i));
            Link(prev, prevPort, pair.In, "audio"); prev = pair.Out; prevPort = "audio";
        }
        var output = Node(new(t, -1, -1, GlobalNodeKind.Output, -1), master ? Loc.T("common.master") : Loc.T("modular.track_output"), owner, x, row)
            .Port("audio", PortKind.Audio, false).Port("audio", PortKind.Audio, true, GlobalRouteKind.Main, Loc.T("modular.global_main_port"));
        if (!master) output.Port("send", PortKind.Audio, true, GlobalRouteKind.Send, Loc.T("modular.global_send_port"));
        output.Detail = Loc.T("modular.global_post_fader");
        Link(prev, prevPort, output, "audio");
        _outputs[t] = output;
        AddModulatorNodes(t, owner, modulators);
        _row = Math.Max(row, _row) + 1;
    }

    private void AddModulatorNodes(int track, string owner, IEnumerable<CvTopologyModulator> modulators)
    {
        int column = 0;
        foreach (var source in modulators)
        {
            var ep = source.Endpoint;
            var mod = Node(new(track, -1, -1, GlobalNodeKind.Modulator, ep.Id),
                $"{ModularView.ModKindLabel((int)source.Kind).title} {ep.Id}", owner, column++, ++_row,
                endpoint: new(ep.TrackIdentity, ep.Identity))
                .Port("cv", PortKind.Cv, true, GlobalRouteKind.Cv);
            if (source.HasInputA) mod.Port("a", PortKind.Cv, false, GlobalRouteKind.Cv, source.HasInputB ? "A" : null);
            if (source.HasInputB) mod.Port("b", PortKind.Cv, false, GlobalRouteKind.Cv, "B");
            if (source.Kind != ModulatorKind.Scope) mod.Port("cv", PortKind.Cv, false, GlobalRouteKind.Cv);
            mod.InputA = source.InputA;
            mod.InputB = source.InputB;
        }
    }

    private (GlobalNode In, GlobalNode Out) Device(GlobalAddress a, string name, string owner, int kind, ref int x, int row, bool bypassed)
    {
        var n = Node(a, name, owner, x++, row);
        n.Bypassed = bypassed;
        bool midi = a.Kind == GlobalNodeKind.MidiEffect, inst = a.Kind == GlobalNodeKind.Instrument;
        if (!inst) n.Port(midi ? "midi" : "audio", midi ? PortKind.Midi : PortKind.Audio, false);
        else n.Port("midi", PortKind.Midi, false);
        n.Port(midi ? "midi" : "audio", midi ? PortKind.Midi : PortKind.Audio, true);
        n.Port("cv", PortKind.Cv, false, GlobalRouteKind.Cv);
        var ownerTrack = TrackOf(a.Track);
        int detector = midi || ownerTrack is null ? 0 : ownerTrack.GetRoutingSidechainKind(a.Rack, a.Chain, inst ? 0 : 1, inst ? -1 : a.Slot);
        if (detector != 0)
            n.Port("key", detector == 2 ? PortKind.Midi : PortKind.Audio, false, GlobalRouteKind.Sidechain,
                detector == 2 ? Loc.T("modular.global_midi_key") : Loc.T("modular.global_sidechain"));
        IRackAccess? access = null;
        int rack = -1;
        if (_tracks.FindById(a.Track) is { } track)
        {
            if (a.Chain == -1)
            {
                if (inst && kind is 3 or 4) access = new InstrumentRackAccess(track.Rack);
                if (!inst && !midi && kind == 5)
                {
                    rack = a.Slot;
                    access = new EffectRackAccess(track.Devices.EffectRackAt(a.Slot), a.Slot);
                }
                if (midi && kind == 6)
                {
                    rack = -1000 - a.Slot;
                    access = new MidiRackAccess(track.Devices.MidiRackAt(a.Slot), a.Slot);
                }
            }
            else if (inst && kind == 4 && a.Rack == -1)
            {
                rack = InstrumentRack.NestedRackAddress(a.Chain);
                access = new EffectRackAccess(track.Rack.NestedRack(a.Chain), rack);
            }
        }
        return access is null ? (n, n) : Rack(n, access, rack, inst, midi, ref x, row);
    }

    private (GlobalNode In, GlobalNode Out) Rack(GlobalNode input, IRackAccess access, int rack, bool inst, bool midi, ref int x, int row)
    {
        input.IsRackInput = true;
        if (inst)
        {
            input.Ports.RemoveAll(p => p.Output && p.Key == "audio");
            input.Port("midi", PortKind.Midi, true);
        }
        int t = input.Address.Track, firstX = x, widest = x;
        string owner = input.Owner + " / " + input.Title;
        var output = Node(input.Address with { Kind = GlobalNodeKind.RackOutput }, Loc.T("modular.out"), owner, x, row,
            ":rack-output:" + input.Address.Kind, input.Key + ":rack-output")
            .Port(midi ? "midi" : "audio", midi ? PortKind.Midi : PortKind.Audio, false)
            .Port(midi ? "midi" : "audio", midi ? PortKind.Midi : PortKind.Audio, true);
        output.OutputMeterOwner = input;
        _layoutDependencies.Add((input, output)); // an empty/silent rack still lays out left-to-right
        int mode = access.RackMode();
        input.Detail = RackKindProfile.For(access.Kind).ModeLabel(mode);
        if (!inst && mode == RackKindProfile.Select)
            input.Detail += " · " + (access.SelectorFollows() ? Loc.T("modular.global_selector_follows")
                : Loc.F("modular.global_selector", (int)Math.Round(access.Selector() * 127)));
        output.Detail = inst ? Loc.F("modular.global_rack_gain", (int)Math.Round(access.RackVolume() * 100))
            : midi ? (access.RackMerge() ? Loc.T("modular.global_merge_notes") : Loc.T("modular.global_repeat_notes"))
            : Loc.F("modular.global_rack_mix", (int)Math.Round(access.RackDryWet() * 100), (int)Math.Round(access.RackVolume() * 100));
        GlobalNode? previousChain = null;
        int chainRow = row;
        for (int c = 0; c < access.ChainCount(); c++)
        {
            // Reserve independent rows before recursive nesting allocates more rows.
            chainRow = Math.Max(chainRow + 1, _row + 1); _row = chainRow;
            int cx = mode == RackKindProfile.Serial && !midi && !inst ? widest : firstX;
            string chainName = access.ChainName(c);
            if (chainName.Length == 0) chainName = Loc.F("modular.global_chain", c + 1);
            string path = owner + " / " + chainName;
            var boundary = Node(new(t, rack, c, GlobalNodeKind.Chain, -1), chainName, owner, cx++, chainRow);
            boundary.Bypassed = access.ChainMute(c);
            boundary.Detail = ChainDetail(access, c);
            string signalKey = inst || midi ? "midi" : "audio";
            var signal = inst || midi ? PortKind.Midi : PortKind.Audio;
            boundary.Port(signalKey, signal, false).Port(signalKey, signal, true);
            Link(previousChain is not null && mode == RackKindProfile.Serial && !midi && !inst ? previousChain : input,
                previousChain is not null && mode == RackKindProfile.Serial && !midi && !inst ? "audio" : signalKey, boundary, signalKey);
            GlobalNode prev = boundary;
            for (int i = 0; i < access.ChainMidiCount(c); i++)
            {
                var child = Device(new(t, rack, c, GlobalNodeKind.MidiEffect, i), access.ChainMidiName(c, i), path,
                    access.ChainMidiKind(c, i), ref cx, chainRow, access.ChainMidiBypassed(c, i));
                Link(prev, "midi", child.In, "midi"); prev = child.Out;
            }
            if (inst)
            {
                var child = Device(new(t, rack, c, GlobalNodeKind.Instrument, -1), access.ChainInstrumentName(c), path,
                    access.ChainInstrumentKind(c), ref cx, chainRow, false);
                Link(prev, "midi", child.In, "midi"); prev = child.Out; signalKey = "audio"; signal = PortKind.Audio;
                if (rack == -1) _partPre[(t, c)] = child.Out;
            }
            for (int i = 0; i < access.ChainDeviceCount(c); i++)
            {
                var child = Device(new(t, rack, c, GlobalNodeKind.AudioEffect, i), access.ChainDeviceName(c, i), path,
                    access.ChainDeviceBuiltinKind(c, i), ref cx, chainRow, access.ChainDeviceBypassed(c, i));
                Link(prev, signalKey, child.In, "audio"); prev = child.Out; signalKey = "audio";
            }
            var end = Node(new(t, rack, c, GlobalNodeKind.Chain, -1), Loc.T("modular.out"), path, cx++, chainRow, ":out")
                .Port(signalKey, signal, false).Port(signalKey, signal, true);
            Link(prev, signalKey, end, signalKey);
            if (inst && rack == -1) _partPost[(t, c)] = end;
            if (previousChain is not null && mode == RackKindProfile.Serial && !inst && !midi)
                Edges.RemoveAll(e => e.From == previousChain && e.To == output);
            Link(end, signalKey, output, midi ? "midi" : "audio");
            previousChain = end;
            widest = Math.Max(widest, cx);
        }
        output.Column = widest;
        if (!inst && (midi ? access.RackThru() : access.RackDryWet() < 1 || access.ChainCount() == 0))
        {
            string through = midi ? "thru" : "dry";
            input.Port(through, midi ? PortKind.Midi : PortKind.Audio, true, label: midi
                ? Loc.T("modular.global_unmatched_notes") : access.ChainCount() == 0 ? Loc.T("modular.global_pass_through") : Loc.T("modular.global_dry"));
            Link(input, through, output, midi ? "midi" : "audio");
        }
        // A bypassed rack goes directly through; branches remain visible as configured paths.
        if (input.Bypassed && !inst)
        {
            input.Port("bypass", midi ? PortKind.Midi : PortKind.Audio, true, label: Loc.T("modular.global_bypassed_signal"));
            Link(input, "bypass", output, midi ? "midi" : "audio");
        }
        x = widest + 1;
        return (input, output);
    }
    private static string ChainDetail(IRackAccess access, int chain)
    {
        access.ChainZone(chain, out int kl, out int kh, out int vl, out int vh);
        if (access.Kind == RackKind.AudioEffect)
        {
            access.SelectRange(chain, out int lo, out int hi);
            return Loc.F("modular.global_select_range", lo, hi);
        }
        string detail = Loc.F("modular.global_zone", kl, kh, vl, vh);
        if (access.Kind == RackKind.MidiEffect && access.RackMode() == RackKindProfile.Select)
        {
            access.SelectRange(chain, out int lo, out int hi);
            detail += " · " + Loc.F("modular.global_select_range", lo, hi);
        }
        return detail;
    }

    private void Routes(List<(Track Track, TrackSnapshot Snapshot)> tracks, Track master)
    {
        foreach (var (track, t) in tracks)
        {
            int dest = track.GetMainOutput();
            if (dest == -2) dest = t.GroupId > 0 ? t.GroupId : master.Id;
            if (dest == -1) _outputs[t.Id].Detail += " · " + Loc.T("modular.global_main_disconnected");
            else if (_inputs.TryGetValue(dest, out var target)) Link(_outputs[t.Id], "audio", target, "audio", GlobalRouteKind.Main);
            else
            {
                var missing = Node(new(t.Id, -1, -1, GlobalNodeKind.Endpoint, dest), Loc.T("modular.global_missing_destination"),
                    _outputs[t.Id].Owner, _outputs[t.Id].Column + 1, _outputs[t.Id].Row, ":main-missing");
                missing.Missing = true;
                missing.Port("audio", PortKind.Audio, false, GlobalRouteKind.Main);
                Link(_outputs[t.Id], "audio", missing, "audio", GlobalRouteKind.Main);
            }
            foreach (var (_, ret) in tracks.Where(v => v.Snapshot.Kind == TrackKind.Return))
            {
                int bus = _tracks.GetReturnIndex(ret.Id);
                float level = track.GetSend(bus);
                if (level == 0) continue;
                Link(_outputs[t.Id], "send", _inputs[ret.Id], "audio", GlobalRouteKind.Send, bus, level: level);
            }
            if (t.Kind == TrackKind.Audio && track.Monitor)
            {
                int source = track.RecordInputSource;
                if (source > 0 && _outputs.TryGetValue(source, out var monitored))
                {
                    monitored.Port("monitor", PortKind.Audio, true, GlobalRouteKind.Monitor, Loc.T("modular.global_previous_block"));
                    Link(monitored, "monitor", _inputs[t.Id], "audio", GlobalRouteKind.Monitor);
                }
                else if (source > 0) Missing(source, _inputs[t.Id], "audio", PortKind.Audio, GlobalRouteKind.Monitor);
            }
            if (t.Kind == TrackKind.Instrument)
            {
                var instrument = _addressed[new(t.Id, -1, -1, GlobalNodeKind.Instrument, -1)];
                foreach (int source in track.GetMidiSources())
                {
                    if (_midiOutputs.TryGetValue(source, out var from)) Link(from, "midi", instrument, "midi_in", GlobalRouteKind.Midi);
                    else Missing(source, instrument, "midi_in", PortKind.Midi, GlobalRouteKind.Midi);
                }
            }
        }
        foreach (var n in Nodes.ToArray())
        {
            var a = n.Address;
            if (!n.Ports.Any(p => p.Key == "key")) continue;
            if (TrackOf(a.Track) is not { } ownerTrack || !ownerTrack.TryGetRoutingSidechain(a.Rack, a.Chain, a.Kind == GlobalNodeKind.Instrument ? 0 : 1,
                a.Kind == GlobalNodeKind.Instrument ? -1 : a.Slot, out var settings)) continue;
            int source = settings.Source, part = settings.Part; bool pre = settings.TapPre;
            var signal = n.Ports.Single(p => p.Key == "key").Signal;
            if (source < 0) continue;
            if (signal == PortKind.Midi)
            {
                if (_midiOutputs.TryGetValue(source, out var midiFrom)) Link(midiFrom, "midi", n, "key", GlobalRouteKind.Sidechain, pre: pre);
                else Missing(source, n, "key", PortKind.Midi, GlobalRouteKind.Sidechain, pre: pre);
                continue;
            }
            if (part == SidechainKey.Missing)
            {
                Missing(source, n, "key", PortKind.Audio, GlobalRouteKind.Sidechain, part, pre);
                continue;
            }
            if (_outputs.TryGetValue(source, out var from))
            {
                if (part >= 0)
                {
                    if ((pre ? _partPre : _partPost).TryGetValue((source, part), out var partNode)) from = partNode;
                    else if (_instrumentAudio.TryGetValue(source, out var instrument)) from = instrument;
                }
                string port = $"key:{part}:{pre}";
                string label = part >= 0 ? (TrackOf(source)?.Devices.GetPartName(part) ?? "") : pre ? Loc.T("modular.global_pre_effects") : Loc.T("modular.global_post_fader");
                from.Port(port, PortKind.Audio, true, GlobalRouteKind.Sidechain, label);
                Link(from, port, n, "key", GlobalRouteKind.Sidechain, part: part, pre: pre);
            }
            else Missing(source, n, "key", PortKind.Audio, GlobalRouteKind.Sidechain, part, pre);
        }
    }

    private void AddHardwareRoutes()
    {
        foreach (var row in MidiRoutesQuery.Rows(_tracks, _midi))
        {
            var input = _inputs[row.TrackId];
            if (row.AllInputs)
            {
                var from = Node(new(row.TrackId, -1, -1, GlobalNodeKind.Endpoint, -1), Loc.T("midi_input.all_inputs"), input.Owner, -1, input.Row, ":all");
                from.Detail = row.AllInputsChannels;
                from.Port("midi", PortKind.Midi, true, GlobalRouteKind.Hardware);
                Link(from, "midi", input, "midi", GlobalRouteKind.Hardware);
            }
            foreach (var end in row.Inputs)
            {
                var from = Node(new(row.TrackId, -1, -1, GlobalNodeKind.Endpoint, -1), end.Name, input.Owner, -1, ++_row, ":" + end.Key);
                from.Detail = end.Detail; from.Missing = end.Availability != RouteAvailability.Available;
                from.Port("midi", PortKind.Midi, true, GlobalRouteKind.Hardware);
                Link(from, "midi", input, "midi", GlobalRouteKind.Hardware);
            }
            if (row.Destination is { } output)
            {
                var inst = _addressed[new(row.TrackId, -1, -1, GlobalNodeKind.Instrument, -1)];
                inst.Port("external", PortKind.Midi, true, GlobalRouteKind.Hardware, output.Detail);
                var to = Node(new(row.TrackId, -1, -1, GlobalNodeKind.Endpoint, -1), output.Name, input.Owner, inst.Column + 1, ++_row, ":out:" + output.Key);
                to.Detail = output.Detail; to.Missing = output.Availability != RouteAvailability.Available;
                to.Port("midi", PortKind.Midi, false, GlobalRouteKind.Hardware);
                Link(inst, "external", to, "midi", GlobalRouteKind.Hardware);
            }
        }
    }

    private void AddCvRoutes(CvTopology cv)
    {
        foreach (var link in cv.Links)
        {
            if (CvNode(link.Source) is not { } from || CvNode(link.Target) is not { } to) continue;
            int parameter = link.Target.Parameter;
            string sourcePort = link.Source.Kind == CvObjectKind.Modulator ? "cv" : $"param:{link.Source.Parameter}";
            from.Port(sourcePort, PortKind.Cv, true, GlobalRouteKind.Cv,
                sourcePort == "cv" ? "CV" : GlobalParamName(from.Address, link.Source.Parameter));
            string targetPort = $"cv:{link.Identity}";
            to.Port(targetPort, PortKind.Cv, false, GlobalRouteKind.Cv, GlobalParamName(to.Address, parameter), parameter);
            Edges.Add(new(from, sourcePort, to, targetPort, GlobalRouteKind.Cv, RouteIndex: link.Index,
                Identity: link.Identity, Parameter: parameter));
        }
        AddDepthRoutes(cv);
        foreach (var source in cv.Modulators)
        {
            var ep = source.Endpoint;
            if (!_addressed.TryGetValue(new(ep.TrackId, -1, -1, GlobalNodeKind.Modulator, ep.Id), out var node)) continue;
            AddModInput(node, ModulatorInput.A, node.InputA);
            AddModInput(node, ModulatorInput.B, node.InputB);
        }
    }

    // A cable into another cable's depth ends at that cable, which can itself drive a third.
    private void AddDepthRoutes(CvTopology cv)
    {
        var waiting = cv.Links.Where(l => l.Target.Kind == CvObjectKind.Cable).ToList();
        for (bool found = true; found;)
        {
            found = false;
            foreach (var link in waiting.ToArray())
            {
                var on = Edges.FirstOrDefault(e => e.Identity != 0 && e.Identity == link.Target.Identity.Object && e.From.Address.Track == link.Target.Track);
                if (on is null || CvNode(link.Source) is not { } from) continue;
                waiting.Remove(link);
                string port = link.Source.Kind == CvObjectKind.Modulator ? "cv" : $"param:{link.Source.Parameter}";
                from.Port(port, PortKind.Cv, true, GlobalRouteKind.Cv, port == "cv" ? "CV" : GlobalParamName(from.Address, link.Source.Parameter));
                Edges.Add(new(from, port, on.To, on.ToPort, GlobalRouteKind.Cv, RouteIndex: link.Index, Identity: link.Identity, Parameter: 0,
                    OnCable: on.Identity, OnCableTrack: link.Target.Track));
                found = true;
            }
        }
    }

    private GlobalNode? CvNode(CvPortAddress port)
    {
        var kind = NodeKindOf(port.Kind);
        return _addressed.TryGetValue(new(port.Track, port.Rack, port.Chain, kind, port.Slot), out var node)
            && node.TrackId == port.Identity.Track && node.ObjectId == port.Identity.Object ? node : null;
    }

    /// <summary>The node a cable's end sits on; the two enums number modulators differently.</summary>
    internal static GlobalNodeKind NodeKindOf(CvObjectKind kind) => kind == CvObjectKind.Modulator ? GlobalNodeKind.Modulator : (GlobalNodeKind)kind;

    private void AddModInput(GlobalNode target, ModulatorInput port, ModulatorEndpoint source)
    {
        if (source.Id < 0) return;
        if (!_addressed.TryGetValue(new(source.TrackId, -1, -1, GlobalNodeKind.Modulator, source.Id), out var from))
        {
            from = Node(new(source.TrackId, -1, -1, GlobalNodeKind.Endpoint, source.Id),
                Loc.F("modular.global_missing_modulator", source.Id), target.Owner, -1, ++_row, $":mod-input:{target.Key}:{(int)port}");
            from.Missing = true;
            from.Port("cv", PortKind.Cv, true, GlobalRouteKind.Cv);
        }
        Edges.Add(new(from, "cv", target, port == ModulatorInput.A ? "a" : "b", GlobalRouteKind.Cv, ModInput: port));
    }

    private string GlobalParamName(GlobalAddress a, int param) => TrackOf(a.Track) is { } track ? ParamName(track, a, param) : "";

    internal static string ParamName(Track track, GlobalAddress a, int param)
    {
        if (a.Chain < 0) return a.Kind switch
        {
            GlobalNodeKind.Modulator => ModularView.CableTargets.ModulatorFieldName(track.Modulation, a.Slot, param),
            GlobalNodeKind.Instrument => track.Devices.GetPluginParameterName(-1, param),
            GlobalNodeKind.MidiEffect => track.Devices.GetMidiEffectParameterName(a.Slot, param),
            _ => track.Devices.GetAudioEffectParameterName(a.Slot, param),
        };
        IRackAccess access = RackFor(track, a.Rack);
        return a.Kind switch
        {
            GlobalNodeKind.Instrument => access.ChainInstrumentParamName(a.Chain, param),
            GlobalNodeKind.MidiEffect => access.ChainMidiParamName(a.Chain, a.Slot, param),
            _ => access.ChainDeviceParamName(a.Chain, a.Slot, param),
        };
    }

    private static IRackAccess RackFor(Track track, int rack) => InstrumentRack.NestedRackChain(rack) is int outerChain
        ? new EffectRackAccess(track.Rack.NestedRack(outerChain), rack)
        : rack <= -1000 ? new MidiRackAccess(track.Devices.MidiRackAt(-1000 - rack), -1000 - rack)
        : rack < 0 ? new InstrumentRackAccess(track.Rack) : new EffectRackAccess(track.Devices.EffectRackAt(rack), rack);

    // Main/MIDI/sends flow left-to-right. Sidechains/CV can deliberately run backwards,
    // so they do not impose ordering on a presentation layout.
    private void LayoutColumns()
    {
        var edges = Edges.Where(e => e.Kind is not (GlobalRouteKind.Cv or GlobalRouteKind.Sidechain)).ToArray();
        var remaining = Nodes.ToDictionary(n => n, n => 0);
        var outgoing = Nodes.ToDictionary(n => n, n => new List<GlobalNode>());
        foreach (var edge in edges) { remaining[edge.To]++; outgoing[edge.From].Add(edge.To); }
        foreach (var edge in _layoutDependencies) { remaining[edge.To]++; outgoing[edge.From].Add(edge.To); }
        var ready = new Queue<GlobalNode>(Nodes.Where(n => remaining[n] == 0));
        var ranks = Nodes.ToDictionary(n => n, _ => 0);
        while (ready.TryDequeue(out var node))
        {
            node.Column = ranks[node];
            foreach (var to in outgoing[node])
            {
                ranks[to] = Math.Max(ranks[to], ranks[node] + 1);
                if (--remaining[to] == 0) ready.Enqueue(to);
            }
        }
    }

    private void Missing(int source, GlobalNode to, string port, PortKind signal, GlobalRouteKind role, int part = -1, bool pre = false)
    {
        var from = Node(new(source, -1, -1, GlobalNodeKind.Endpoint, -1), Loc.T("modular.global_missing_source"), "", -1, ++_row, ":" + to.Key);
        from.Missing = true; from.Port("missing", signal, true, role); Link(from, "missing", to, port, role, part: part, pre: pre);
    }
}
