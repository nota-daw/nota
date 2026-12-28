// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The transport's BPM field. While the master Tempo lane leads it shows the lane's tempo; a change
// takes the tempo over or is recorded into the lane, like any automated control (specs/146).

using System;
using Avalonia.Controls;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;

namespace Nota.App;

internal static class TempoField
{
    public static DragNumber Create(TransportViewModel transport, double fontSize = NotaType.Readout)
    {
        // Two decimals (almanac § Numbers); a drag lands on whole BPM (half a BPM per pixel), the
        // hundredths come from double-click-to-type.
        var field = new DragNumber((double)transport.Bpm, 20, 300, 0.5, "0.00", fontSize: fontSize, dragSnap: 1);
        void ShowAutomated() => ToolTip.SetTip(field, transport.TempoAutomated ? Loc.T("transport.tempo_automated") : null);
        field.ValueChanged += v => transport.Bpm = (decimal)Math.Round(v, 2);
        field.GestureBegin += transport.BeginTempoDrag;
        field.GestureEnd += transport.EndTempoDrag;
        AutomationMarker.SetMasterTarget(field, AutomationTarget.Tempo);
        ShowAutomated();
        transport.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(transport.TempoAutomated)) ShowAutomated();
            else if (e.PropertyName == nameof(transport.Bpm)) field.Value = (double)transport.Bpm;
        };
        return field;
    }
}
