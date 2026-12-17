// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The device boxes as the patch board draws them (specs/127 T130): a device box's ports become
// the board's ports — a note wire is drawn dashed like an event, audio and control solid — and
// each port's tooltip says its kind. A control or audio input with no wire takes a number in
// the box. Wires are checked by the device patch compiler's own rule.

using System.Text.Json.Nodes;
using Nota.Application.Localization;
using Nota.Application.Patches;
using ValueType = Nota.Application.Patches.ValueType;

namespace Nota.Scripting.Patches;

public sealed class DevicePatchCatalog(DeviceBlocks blocks) : IPatchCatalog
{
    public IReadOnlyList<BlockDef> All { get; } = blocks.All.Select(d => Convert(d)).ToList();

    public BlockDef? Def(PatchDocument doc, PatchBlock block)
    {
        if (blocks.Find(block.Type) is null) return null;
        var ports = DevicePatchCompiler.PortsOf(doc, blocks, block);
        // A formula audio runs through is drawn as audio, as the lowering and CheckWire read it:
        // its outputs, and each input whose wire brings audio.
        if (block.Type == "formula" && AudioOf(doc) is var audio && audio.Contains(block.Id))
        {
            bool Brings(string input) => doc.Wires.FirstOrDefault(w => w.ToBlock == block.Id && w.ToPort == input) is { } w
                && doc.Block(w.FromBlock) is { } from
                && (from.Type == "formula" ? audio.Contains(from.Id)
                    : DevicePatchCompiler.PortsOf(doc, blocks, from).Outputs.FirstOrDefault(o => o.Name == w.FromPort)?.Kind == DevicePort.Audio);
            ports = ports with
            {
                Inputs = ports.Inputs.Select(p => Brings(p.Name) ? p with { Kind = DevicePort.Audio } : p).ToList(),
                Outputs = ports.Outputs.Select(p => p with { Kind = DevicePort.Audio }).ToList(),
            };
        }
        return Convert(ports);
    }

    // The audio formulas of a document, worked out once per document: the board asks for every
    // wire on every redraw. A device patch is never rewired in place (each edit is a new
    // document), so its wires are its own; the count is checked all the same.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PatchDocument, Tuple<int, HashSet<string>>> _audio = new();

    private HashSet<string> AudioOf(PatchDocument doc)
    {
        int wires = doc.WireCount;
        if (_audio.TryGetValue(doc, out var known) && known.Item1 == wires) return known.Item2;
        var audio = DevicePatchCompiler.AudioFormulas(doc, blocks);
        _audio.AddOrUpdate(doc, Tuple.Create(wires, audio));
        return audio;
    }

    private static BlockDef Convert(DeviceBlockDef d)
    {
        string family = d.Group == DeviceBlocks.Ends ? Loc.T("patch.device.ends")
            : d.Group == DeviceBlocks.Values ? Loc.T("patch.kind.value")
            : d.Group[(d.Group.LastIndexOf('·') + 1)..].Trim();
        var inputs = d.Inputs.Select(Port).ToList();
        // A Number box's value is typed in the box (no wire goes there); the lowering reads it.
        if (d.Type == "value.number")
            inputs.Add(new PortDef("value", Loc.T("patch.device.number_value"), PortKind.Value, ValueType.Number, JsonValue.Create(0.0), InlineOnly: true, Carries: PortSignal.Control));
        return new BlockDef(d.Type, d.Title, d.Group, d.Group == DeviceBlocks.Ends ? BlockFamily.Event : BlockFamily.Value,
            d.Description, inputs, d.Outputs.Select(Port).ToList(), Tool: family, Signals: true);
    }

    public string? CheckWire(PatchDocument doc, PatchWire wire) => DevicePatchCompiler.CheckWire(doc, blocks, wire);

    public CompiledPatch Compile(PatchDocument doc)
    {
        var lowered = DevicePatchCompiler.Lower(doc, blocks.Intrinsics);
        return new CompiledPatch(lowered.Script, lowered.Errors.Select(e => new PatchError(e.Message, e.Block)).ToList(), []);
    }

    private static PortDef Port(DevicePortDef p) => new(
        p.Name, p.Name, p.Kind == DevicePort.Midi ? PortKind.Event : PortKind.Value, ValueType.Number,
        p.Default is double d ? JsonValue.Create(d) : null, Signal: Word(p.Kind), Carries: p.Kind switch
        {
            DevicePort.Audio => PortSignal.Audio,
            DevicePort.Midi => PortSignal.Note,
            DevicePort.Trigger => PortSignal.Trigger,
            _ => PortSignal.Control,
        });

    private static string Word(DevicePort p) => p switch
    {
        DevicePort.Audio => Loc.T("patch.device.audio"),
        DevicePort.Midi => Loc.T("patch.device.note"),
        DevicePort.Trigger => Loc.T("patch.device.trigger"),
        _ => Loc.T("patch.device.control"),
    };
}
