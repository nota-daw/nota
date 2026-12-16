// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the Custom MIDI effect's card (specs/127 step 5): the knobs its script
// declares, in slot order, five to a row; a status line when the device is not running (no
// script yet, a script this Nota has not allowed, or stopped by a fault) with what to do; Edit
// in the header opens the same editor window as the Custom audio effect, on the MIDI chain.

using Avalonia;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App.CustomDevices;

internal sealed class CustomMidiBody : IMidiDeviceBody
{
    /// <summary>The engine's kind for a Custom MIDI effect.</summary>
    public const int Kind = CustomDeviceKinds.Midi;

    private const int Chain = CustomDeviceKinds.MidiChain;

    public double Width => 300;

    public double WidthFor(DeviceCardContext ctx, int index) => CustomDeviceCard.WidthFor(ctx.TrackId, index, Chain, Width);

    public Control? HeaderAccessory(DeviceCardContext ctx, int index)
    {
        if (!MainWindow.ScriptingOn) return null;
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        ToolTip.SetTip(edit, Loc.T("custom.card.edit_tip"));
        edit.Click += (_, _) => Open(ctx, index, edit);
        return edit;
    }

    private static void Open(DeviceCardContext ctx, int index, Control anchor)
    {
        if (CustomDeviceUi.Editing is not { } svc || CustomDeviceUi.Engine is not { } custom || ctx.Tracks is not { } tracks) return;
        DeviceEditorWindow.Show(svc, custom, tracks, ctx.TrackId, index, TopLevel.GetTopLevel(anchor) as Window, ctx.RequestRebuild, Chain);
    }

    public Control Build(DeviceCardContext ctx, int index)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } target) return new StackPanel();
        var devices = target.Devices;
        var automation = target.Automation;
        int track = ctx.TrackId, di = index;
        var access = new CustomParamAccess(
            slot => devices.GetMidiEffectParameter(di, slot),
            slot => devices.GetMidiEffectParameterDefault(di, slot),
            (slot, v) => devices.SetMidiEffectParameter(di, slot, v),
            slot => automation.BeginWrite(AutomationTarget.MidiEffectParameter, di, slot, ""),
            slot => automation.EndWrite(AutomationTarget.MidiEffectParameter, di, slot, ""),
            (knob, slot, name) => MidiLearn.Bind(knob, MidiTarget.MidiDeviceParam(track, di, slot), name));
        return CustomDeviceCard.Build(ctx, di, Chain, access, sections: false, edit: null);
    }
}
