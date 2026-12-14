// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the Custom audio effect's card (specs/127 T099): the knobs its script
// declares, in slot order, eleven to a row; a status row when the device is not running (no
// script yet, a script this Nota has not allowed, or stopped by a fault) with what to do; Edit
// in the header opens the device's editor window. The card keeps the shared shell (name ·
// preset menu · "Custom" tag · power) and the 700 × 260 size.

using System;
using Avalonia;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App.CustomDevices;

internal sealed class CustomDeviceBody : IDeviceBody
{
    /// <summary>The engine's kind for a Custom audio effect.</summary>
    public const int Kind = CustomDeviceKinds.Audio;

    public double Width => 700;
    public string? Subtitle => "Custom";

    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex)
    {
        // With Scripting off (Settings › Experimental) the device plays, but is not edited here.
        if (!MainWindow.ScriptingOn) return null;
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        ToolTip.SetTip(edit, Loc.T("custom.card.edit_tip"));
        edit.Click += (_, _) => Open(ctx.Tracks, CustomDeviceUi.Engine, ctx.TrackId, deviceIndex, edit, ctx.RequestRebuild);
        return edit;
    }

    /// <summary>Open a custom device's editor (the card's Edit, its menu, the palette).</summary>
    public static void Open(TrackCollection? tracks, Nota.Engine.CustomDevices? custom, int trackId, int deviceIndex, Control? anchor, Action applied)
    {
        if (CustomDeviceUi.Editing is not { } svc || tracks is null || custom is null) return;
        DeviceEditorWindow.Show(svc, custom, tracks, trackId, deviceIndex, anchor is null ? null : TopLevel.GetTopLevel(anchor) as Window, applied);
    }

    public Control Build(DeviceCardContext ctx, int deviceIndex)
    {
        var e = ctx.EditEffect(deviceIndex);
        int track = ctx.TrackId, di = deviceIndex;
        var access = new CustomParamAccess(slot => e.Get(slot), slot => e.Default(slot), e.Set, e.Begin, e.End, (knob, slot, name) => MidiLearn.Bind(knob, MidiTarget.DeviceParam(track, di, slot), name));
        Action? edit = MainWindow.ScriptingOn ? () => Open(ctx.Tracks, CustomDeviceUi.Engine, track, di, null, ctx.RequestRebuild) : null;
        return CustomDeviceCard.Build(ctx, di, 0, access, sections: true, edit);
    }
}
