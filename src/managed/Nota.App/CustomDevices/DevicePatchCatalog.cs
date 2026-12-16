// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The device boxes as the patch board draws them (specs/127 T130): a device box's ports become
// the board's ports — a note wire is drawn dashed like an event, audio and control solid — and
// each port's tooltip says its kind. A control or audio input with no wire takes a number in
// the box. Wires are checked by the device patch compiler's own rule.

using System.Linq;
using System.Text.Json.Nodes;
using Nota.App.Scripting;
using Nota.Application.Localization;
using Nota.Scripting.Patches;

namespace Nota.App.CustomDevices;

internal sealed class DevicePatchCatalog(DeviceBlocks blocks) : IPatchCatalog
{
    public DeviceBlocks Blocks => blocks;

    public BlockDef? Def(PatchDocument doc, PatchBlock block)
    {
        if (blocks.Find(block.Type) is null) return null;
        var d = DevicePatchCompiler.PortsOf(doc, blocks, block);
        string family = d.Group == DeviceBlocks.Ends ? Loc.T("patch.device.ends")
            : d.Group == DeviceBlocks.Values ? Loc.T("patch.kind.value")
            : d.Group[(d.Group.LastIndexOf('·') + 1)..].Trim();
        return new BlockDef(d.Type, d.Title, d.Group, d.Group == DeviceBlocks.Ends ? BlockFamily.Event : BlockFamily.Value,
            d.Description, d.Inputs.Select(Port).ToList(), d.Outputs.Select(Port).ToList(), Tool: family);
    }

    public string? CheckWire(PatchDocument doc, PatchWire wire) => DevicePatchCompiler.CheckWire(doc, blocks, wire);

    private static PortDef Port(DevicePortDef p) => new(
        p.Name, p.Name, p.Kind == DevicePort.Midi ? PortKind.Event : PortKind.Value, ValueType.Number,
        p.Default is double d ? JsonValue.Create(d) : null, Signal: Word(p.Kind));

    private static string Word(DevicePort p) => p switch
    {
        DevicePort.Audio => Loc.T("patch.device.audio"),
        DevicePort.Midi => Loc.T("patch.device.note"),
        DevicePort.Trigger => Loc.T("patch.device.trigger"),
        _ => Loc.T("patch.device.control"),
    };
}
