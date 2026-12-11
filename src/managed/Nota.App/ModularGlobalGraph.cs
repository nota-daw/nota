// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// A projection of real engine paths, independent of canvas positions. Addresses retain the
// owning track and rack context; a Global node must never borrow the selected track's slot.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Midi;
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
    int RouteIndex = -1, int SourcePart = -1, bool TapPre = false, float Level = 1, int ModInputField = -1, ulong Identity = 0, int Parameter = -1)
{
    public bool Editable => Kind is GlobalRouteKind.Main or GlobalRouteKind.Send or GlobalRouteKind.Midi or GlobalRouteKind.Sidechain or GlobalRouteKind.Cv;
}

internal sealed class ModularGlobalGraph
{
    public List<GlobalNode> Nodes { get; } = new();
    public List<GlobalEdge> Edges { get; } = new();
    private readonly IAudioEngine _engine;
    private readonly Dictionary<int, GlobalNode> _inputs = new(), _outputs = new(), _midiOutputs = new();
    private readonly Dictionary<GlobalAddress, GlobalNode> _addressed = new();
    private readonly Dictionary<(int Track, int Part), GlobalNode> _partPre = new(), _partPost = new();
    private readonly Dictionary<int, GlobalNode> _instrumentAudio = new();
    private readonly List<(GlobalNode From, GlobalNode To)> _layoutDependencies = new();
    private int _row;
    private ModularGlobalGraph(IAudioEngine engine) => _engine = engine;
    public static ModularGlobalGraph Build(IAudioEngine engine)
    {
        var graph = new ModularGlobalGraph(engine);
        var tracks = new List<NotaTrackInfo>();
        for (int i = 0; i < engine.TrackCount; i++) if (engine.TryGetTrackInfo(i, out var t)) tracks.Add(t);
        foreach (var t in tracks) graph.Track(t, false);
        graph.Track(new NotaTrackInfo { Id = engine.MasterTrackId, Type = 0, GroupId = -1 }, true);
        graph.Routes(tracks);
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
            var a = Edges[i]; var b = other.Edges[i];
            if (a.From.Key != b.From.Key || a.To.Key != b.To.Key || a.FromPort != b.FromPort || a.ToPort != b.ToPort
                || a.Kind != b.Kind || a.RouteIndex != b.RouteIndex || a.SourcePart != b.SourcePart || a.TapPre != b.TapPre
                || a.ModInputField != b.ModInputField || a.Identity != b.Identity || a.Parameter != b.Parameter) return false;
        }
        return true;
    }

    private GlobalNode Node(GlobalAddress a, string name, string owner, int column, int row, string suffix = "", string? runtimeKey = null)
    {
        ulong id = a.Kind is GlobalNodeKind.Input or GlobalNodeKind.Output ? _engine.RoutingObjectId(a.Track, -1, -1, 4, -1)
            : a.Kind == GlobalNodeKind.Modulator ? _engine.RoutingObjectId(a.Track, -1, -1, 5, a.Slot)
            : (int)a.Kind <= 3 ? _engine.RoutingObjectId(a.Track, a.Rack, a.Chain, (int)a.Kind, a.Slot) : 0;
        string key = runtimeKey ?? (id > 0 ? $"g:{a.Track}:{(int)a.Kind}:{id}{suffix}" : $"g:{a.DocumentPath}{suffix}");
        var node = new GlobalNode(key, name, owner, a, column, row) { ObjectId = id, TrackId = _engine.RoutingObjectId(a.Track, -1, -1, 4, -1) };
        node.PersistenceSuffix = suffix;
        Nodes.Add(node);
        if (suffix.Length == 0) _addressed[a] = node;
        return node;
    }
    private void Link(GlobalNode from, string fromPort, GlobalNode to, string toPort, GlobalRouteKind kind = GlobalRouteKind.Fixed,
        int index = -1, int part = -1, bool pre = false, float level = 1)
        => Edges.Add(new(from, fromPort, to, toPort, kind, index, part, pre, level));

    private void Track(NotaTrackInfo track, bool master)
    {
        int t = track.Id, row = _row, x = 0;
        string owner = master ? Loc.T("common.master") : _engine.GetTrackName(t);
        if (owner.Length == 0) owner = Loc.F("common.track_n", t);
        string inputName = master || track.IsGroup || track.IsReturn ? Loc.T("modular.tracks_in")
            : track.IsInstrument ? Loc.T("modular.global_midi_source") : Loc.T("modular.audio_in");
        var input = Node(new(t, -1, -1, GlobalNodeKind.Input, -1), inputName, owner, x++, row);
        input.Port(track.IsInstrument ? "midi" : "audio", track.IsInstrument ? PortKind.Midi : PortKind.Audio, true);
        if (master || track.IsGroup || track.IsReturn || !track.IsInstrument)
            input.Port("audio", PortKind.Audio, false, GlobalRouteKind.Main);
        if (track.IsInstrument) input.Port("midi", PortKind.Midi, false, GlobalRouteKind.Hardware);
        _inputs[t] = input;
        GlobalNode prev = input;
        string prevPort = track.IsInstrument ? "midi" : "audio";
        if (track.IsInstrument)
        {
            for (int i = 0; i < _engine.TrackMidiEffectCount(t); i++)
            {
                var pair = Device(new(t, -1, -1, GlobalNodeKind.MidiEffect, i), _engine.MidiEffectName(t, i), owner,
                    _engine.MidiEffectKind(t, i), ref x, row, _engine.MidiEffectBypassed(t, i));
                Link(prev, prevPort, pair.In, "midi"); prev = pair.Out; prevPort = "midi";
            }
            _midiOutputs[t] = prev;
            prev.Port("midi", PortKind.Midi, true, GlobalRouteKind.Midi);
            var instrument = Device(new(t, -1, -1, GlobalNodeKind.Instrument, -1), _engine.DeviceName(t, -1), owner,
                _engine.TrackInstrumentKind(t), ref x, row, _engine.DeviceBypassed(t, -1));
            Link(prev, "midi", instrument.In, "midi"); prev = instrument.Out; prevPort = "audio";
            _instrumentAudio[t] = instrument.Out;
            // The legacy internal MIDI source bypasses the receiving track's MIDI effects.
            instrument.In.Port("midi_in", PortKind.Midi, false, GlobalRouteKind.Midi, Loc.T("modular.midi_in"));
        }
        for (int i = 0; i < _engine.TrackDeviceCount(t); i++)
        {
            var pair = Device(new(t, -1, -1, GlobalNodeKind.AudioEffect, i), _engine.DeviceName(t, i), owner,
                _engine.TrackDeviceBuiltinKind(t, i), ref x, row, _engine.DeviceBypassed(t, i));
            Link(prev, prevPort, pair.In, "audio"); prev = pair.Out; prevPort = "audio";
        }
        var output = Node(new(t, -1, -1, GlobalNodeKind.Output, -1), master ? Loc.T("common.master") : Loc.T("modular.track_output"), owner, x, row)
            .Port("audio", PortKind.Audio, false).Port("audio", PortKind.Audio, true, GlobalRouteKind.Main, Loc.T("modular.global_main_port"));
        if (!master) output.Port("send", PortKind.Audio, true, GlobalRouteKind.Send, Loc.T("modular.global_send_port"));
        output.Detail = Loc.T("modular.global_post_fader");
        Link(prev, prevPort, output, "audio");
        _outputs[t] = output;
        // Modulators are separate nodes, never hidden in a track summary.
        for (int i = 0; i < _engine.ModulatorCount(t); i++)
        {
            int id = _engine.ModulatorIdAt(t, i);
            int kind = _engine.ModulatorKind(t, id);
            var mod = Node(new(t, -1, -1, GlobalNodeKind.Modulator, id), $"{ModularView.ModKindLabel(kind).title} {id}", owner, i, ++_row)
                .Port("cv", PortKind.Cv, true, GlobalRouteKind.Cv);
            if (kind == 5) mod.Port("a", PortKind.Cv, false, GlobalRouteKind.Cv, "A").Port("b", PortKind.Cv, false, GlobalRouteKind.Cv, "B");
            if (kind == 6) mod.Port("a", PortKind.Cv, false, GlobalRouteKind.Cv);
        }
        _row = Math.Max(row, _row) + 1;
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
        int detector = midi ? 0 : _engine.RoutingSidechainKind(a.Track, a.Rack, a.Chain, inst ? 0 : 1, inst ? -1 : a.Slot);
        if (detector != 0)
            n.Port("key", detector == 2 ? PortKind.Midi : PortKind.Audio, false, GlobalRouteKind.Sidechain,
                detector == 2 ? Loc.T("modular.global_midi_key") : Loc.T("modular.global_sidechain"));
        IRackAccess? access = null;
        int rack = -1;
        if (a.Chain == -1)
        {
            if (inst && kind is 3 or 4) { access = new InstrumentRackAccess(_engine, a.Track); rack = -1; }
            if (!inst && !midi && kind == 5) { access = new EffectRackAccess(_engine, a.Track, a.Slot); rack = a.Slot; }
            if (midi && kind == 6) { access = new MidiRackAccess(_engine, a.Track, a.Slot); rack = -1000 - a.Slot; }
        }
        else if (inst && kind == 4 && a.Rack == -1)
        {
            access = new InstrumentRackAccess(NestedRackEngineProxy.Create(_engine, a.Chain), a.Track);
            rack = RackMacroMapping.NestedRackBase - a.Chain;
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

    private void Routes(List<NotaTrackInfo> tracks)
    {
        foreach (var t in tracks)
        {
            int dest = _engine.GetTrackMainOutput(t.Id);
            if (dest == -2) dest = t.GroupId > 0 ? t.GroupId : _engine.MasterTrackId;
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
            foreach (var ret in tracks.Where(v => v.IsReturn))
            {
                int bus = _engine.TrackReturnIndex(ret.Id);
                float level = _engine.GetTrackSend(t.Id, bus);
                if (level == 0) continue;
                Link(_outputs[t.Id], "send", _inputs[ret.Id], "audio", GlobalRouteKind.Send, bus, level: level);
            }
            if (t.Type == 0 && _engine.GetTrackMonitor(t.Id))
            {
                int source = _engine.GetTrackRecordInput(t.Id);
                if (source > 0 && _outputs.TryGetValue(source, out var monitored))
                {
                    monitored.Port("monitor", PortKind.Audio, true, GlobalRouteKind.Monitor, Loc.T("modular.global_previous_block"));
                    Link(monitored, "monitor", _inputs[t.Id], "audio", GlobalRouteKind.Monitor);
                }
                else if (source > 0) Missing(source, _inputs[t.Id], "audio", PortKind.Audio, GlobalRouteKind.Monitor);
            }
            if (t.IsInstrument)
            {
                var instrument = _addressed[new(t.Id, -1, -1, GlobalNodeKind.Instrument, -1)];
                foreach (int source in _engine.GetTrackMidiSources(t.Id))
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
            if (!_engine.TryGetRoutingSidechain(a.Track, a.Rack, a.Chain, a.Kind == GlobalNodeKind.Instrument ? 0 : 1,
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
                string label = part >= 0 ? _engine.TrackPartName(source, part) : pre ? Loc.T("modular.global_pre_effects") : Loc.T("modular.global_post_fader");
                from.Port(port, PortKind.Audio, true, GlobalRouteKind.Sidechain, label);
                Link(from, port, n, "key", GlobalRouteKind.Sidechain, part: part, pre: pre);
            }
            else Missing(source, n, "key", PortKind.Audio, GlobalRouteKind.Sidechain, part, pre);
        }
        foreach (var t in tracks.Append(new NotaTrackInfo { Id = _engine.MasterTrackId }))
        {
            for (int i = 0; i < _engine.CvLinkCount(t.Id); i++)
            {
                int targetTrack = _engine.CvLinkTargetTrack(t.Id, i);
                if (targetTrack < 0) targetTrack = t.Id;
                int kind = _engine.CvLinkTargetKind(t.Id, i), dev = _engine.CvLinkDevice(t.Id, i);
                var path = _engine.CvLinkPath(t.Id, i);
                GlobalAddress address = path.TargetChain >= 0
                    ? new(targetTrack, dev, path.TargetChain, path.TargetSlot == -1 ? GlobalNodeKind.Instrument : path.TargetSlot <= RackMacroMapping.MidiDeviceBase ? GlobalNodeKind.MidiEffect : GlobalNodeKind.AudioEffect,
                        path.TargetSlot <= RackMacroMapping.MidiDeviceBase ? RackMacroMapping.MidiDeviceBase - path.TargetSlot : path.TargetSlot)
                    : new(targetTrack, -1, -1, kind == 1 ? GlobalNodeKind.Instrument : kind == 2 ? GlobalNodeKind.MidiEffect : GlobalNodeKind.AudioEffect, kind == 1 ? -1 : dev);
                if (!_addressed.TryGetValue(address, out var to)) continue;
                GlobalNode? from = null;
                if (_engine.CvLinkSourceKind(t.Id, i) == 0)
                    _addressed.TryGetValue(new(t.Id, -1, -1, GlobalNodeKind.Modulator, _engine.CvLinkSource(t.Id, i)), out from);
                else
                {
                    int device = _engine.CvLinkSourceDevice(t.Id, i);
                    GlobalAddress source = path.SourceChain >= 0
                        ? NestedAddress(t.Id, device, path.SourceChain, path.SourceSlot)
                        : new(t.Id, -1, -1, GlobalNodeKind.AudioEffect, device);
                    _addressed.TryGetValue(source, out from);
                }
                if (from is null) continue;
                string sourcePort = _engine.CvLinkSourceKind(t.Id, i) == 0 ? "cv" : $"param:{_engine.CvLinkSourceParam(t.Id, i)}";
                from.Port(sourcePort, PortKind.Cv, true, GlobalRouteKind.Cv,
                    sourcePort == "cv" ? "CV" : GlobalParamName(from.Address, _engine.CvLinkSourceParam(t.Id, i)));
                string targetPort = $"cv:{i}:{t.Id}";
                to.Port(targetPort, PortKind.Cv, false, GlobalRouteKind.Cv, GlobalParamName(to.Address, _engine.CvLinkParam(t.Id, i)), _engine.CvLinkParam(t.Id, i));
                Edges.Add(new(from, sourcePort, to, targetPort, GlobalRouteKind.Cv, RouteIndex: i,
                    Identity: _engine.RoutingCvId(t.Id, i), Parameter: _engine.CvLinkParam(t.Id, i)));
            }
        }
        foreach (var mod in Nodes.Where(n => n.Address.Kind == GlobalNodeKind.Modulator).ToArray())
        {
            int kind = _engine.ModulatorKind(mod.Address.Track, mod.Address.Slot);
            if (kind is not (5 or 6)) continue;
            for (int field = 10; field <= (kind == 5 ? 11 : 10); field++)
            {
                int source = (int)Math.Round(_engine.ModulatorGet(mod.Address.Track, mod.Address.Slot, field));
                if (source < 0) continue;
                if (!_addressed.TryGetValue(new(mod.Address.Track, -1, -1, GlobalNodeKind.Modulator, source), out var from))
                {
                    from = Node(new(mod.Address.Track, -1, -1, GlobalNodeKind.Endpoint, source),
                        Loc.F("modular.global_missing_modulator", source), mod.Owner, -1, ++_row, $":mod-input:{mod.Key}:{field}");
                    from.Missing = true; from.Port("cv", PortKind.Cv, true, GlobalRouteKind.Cv);
                }
                Edges.Add(new(from, "cv", mod, field == 10 ? "a" : "b", GlobalRouteKind.Cv, ModInputField: field));
            }
        }
        foreach (var row in MidiRoutesQuery.Rows(_engine))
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
    private static GlobalAddress NestedAddress(int track, int rack, int chain, int slot)
        => new(track, rack, chain, slot == -1 ? GlobalNodeKind.Instrument : slot <= RackMacroMapping.MidiDeviceBase ? GlobalNodeKind.MidiEffect : GlobalNodeKind.AudioEffect,
            slot <= RackMacroMapping.MidiDeviceBase ? RackMacroMapping.MidiDeviceBase - slot : slot);

    private string GlobalParamName(GlobalAddress a, int param)
    {
        if (a.Chain < 0) return a.Kind switch
        {
            GlobalNodeKind.Instrument => _engine.PluginParamName(a.Track, -1, param),
            GlobalNodeKind.MidiEffect => _engine.MidiEffectParamName(a.Track, a.Slot, param),
            _ => _engine.DeviceParamName(a.Track, a.Slot, param),
        };
        IRackAccess access = RackFor(_engine, a);
        return a.Kind switch
        {
            GlobalNodeKind.Instrument => access.ChainInstrumentParamName(a.Chain, param),
            GlobalNodeKind.MidiEffect => access.ChainMidiParamName(a.Chain, a.Slot, param),
            _ => access.ChainDeviceParamName(a.Chain, a.Slot, param),
        };
    }

    public static IRackAccess RackFor(IAudioEngine engine, GlobalAddress a) => a.Rack <= RackMacroMapping.NestedRackBase
        ? new InstrumentRackAccess(NestedRackEngineProxy.Create(engine, RackMacroMapping.NestedRackBase - a.Rack), a.Track)
        : a.Rack <= -1000 ? new MidiRackAccess(engine, a.Track, -1000 - a.Rack)
        : a.Rack < 0 ? new InstrumentRackAccess(engine, a.Track) : new EffectRackAccess(engine, a.Track, a.Rack);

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
