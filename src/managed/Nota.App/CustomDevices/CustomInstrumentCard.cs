// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the Custom instrument's card (specs/127 step 6, T122): the knobs its script
// declares, in slot order; a row per sample() the script declares, with its length and Load…
// (a file picker, or an audio file dropped on the row) and Clear; a status line when it is not
// running (no script yet, a script this Nota has not allowed, or stopped by a fault) with what
// to do. The header counts the sounding voices against the script's voices, and Edit opens the
// same editor window as the custom effects, on the track's instrument.

using Avalonia;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App.CustomDevices;

internal sealed class CustomInstrumentCard : IInstrumentCard
{
    private const int Dev = CustomDeviceKinds.InstrumentDevice;

    public bool BodyOnly => true;
    public double CardWidth => 420;

    public double WidthFor(DeviceCardContext ctx) => CustomDeviceCard.WidthFor(ctx.TrackId, Dev, 0, CardWidth);
    public string Subtitle => Loc.T("custom.card.instrument_tag");

    private int _track;

    public string? VoiceLabel(InstrumentCardEditing edit, int active) =>
        CustomDeviceUi.Editing?.VoicesOf(_track, Dev, 0) is > 0 and var voices ? $"{active}/{voices}" : null;

    public Control? HeaderAccessory(DeviceCardContext ctx)
    {
        if (!MainWindow.ScriptingOn) return null;
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        ToolTip.SetTip(edit, Loc.T("custom.card.edit_tip"));
        edit.Click += (_, _) =>
        {
            if (CustomDeviceUi.Editing is not { } svc || CustomDeviceUi.Engine is not { } custom || ctx.Tracks is not { } tracks) return;
            DeviceEditorWindow.Show(svc, custom, tracks, ctx.TrackId, Dev, TopLevel.GetTopLevel(edit) as Window, ctx.RequestRebuild);
        };
        return edit;
    }

    public Control Build(DeviceCardContext ctx)
    {
        int track = _track = ctx.TrackId;
        var edit = ctx.EditInstrument();
        var access = new CustomParamAccess(
            slot => edit.Get(slot), slot => edit.Default(slot), edit.Set,
            slot => edit.Begin(edit.Id(slot)), slot => edit.End(edit.Id(slot)),
            (knob, slot, name) => edit.BindLearn(knob, slot, name),
            ctx.AddInstFader);
        var samples = CustomSampleRows.Build(ctx, CustomDeviceUi.Editing, track);
        return CustomDeviceCard.Build(ctx, Dev, 0, access, sections: false, edit: null, samples);
    }
}
