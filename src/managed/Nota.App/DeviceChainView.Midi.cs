// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the MIDI-effect cards (shown before the instrument), wrapped by the
// same shared shell as instruments and effects (BuildCardShell with ChainKind.Midi):
// bypass dot, name, "MIDI" tag, in-header preset picker + A/B + meter (when wide),
// reorder ◀▶, remove ✕ and a drag handle. The body comes from MidiDeviceCardFactory.

using Avalonia;
using Avalonia.Controls;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    private const int MidiRackKind = 6;

    private Control MidiDeviceCard(int index, int count)
    {
        if (CurrentDevices is not { } d) return new Border();
        bool bypassed = d.IsMidiEffectBypassed(index);
        string name = d.GetMidiEffectName(index);
        int kind = d.GetMidiEffectKind(index);
        if (d.IsMidiEffectFolded(index)) return FoldedStrip(ChainKind.Midi, index, name, bypassable: true, bypassed);
        if (kind == MidiRackKind) // the MIDI Effect Rack: the shared rack card, full bleed (specs/040)
        {
            int chains = d.MidiRackAt(index).ChainCount;
            var rackSpec = new ShellSpec(
                Name: name, Subtitle: Loc.Plural("device_chain.rack_chains", chains), DeviceIndex: index, Count: count, Bypassed: bypassed, Bypassable: true,
                CanMove: true, CanDelete: true, PresetKind: kind, IsInstrument: false, Width: 700, Kind: ChainKind.Midi);
            return BuildCardShell(rackSpec, new RackCardView(NewCardContext()).BuildMidiRackBody(index));
        }
        var body = _midiFactory.Resolve(kind);
        var ctx = NewCardContext();
        double width = body.WidthFor(ctx, index);
        var spec = new ShellSpec(
            Name: name, Subtitle: "MIDI", DeviceIndex: index, Count: count, Bypassed: bypassed, Bypassable: true,
            CanMove: true, CanDelete: true, PresetKind: kind, IsInstrument: false, Width: width, Kind: ChainKind.Midi,
            HeaderExtra: body.HeaderAccessory(ctx, index), Compact: width < 300);
        var content = body.Build(ctx, index);
        return BuildCardShell(spec, body.FullBleed ? content : new Border { Padding = new Thickness(NotaSpace.DeviceInset), Child = content });
    }
}
