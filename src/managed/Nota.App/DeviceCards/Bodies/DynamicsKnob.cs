// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia.Controls;
using Nota.Presentation.Devices;

namespace Nota.App;

internal static class DynamicsKnob
{
    // Bind once per control. Returning the refresh lets each section retain
    // its own lifetime, including EQ bands that are rebuilt independently.
    internal static Action Bind(Knob knob, TextBlock value, DynamicsParameter parameter,
        Func<string> format, Action refresh)
    {
        knob.GestureBegin += parameter.Begin;
        knob.GestureEnd += parameter.End;
        knob.ValueChanged += next =>
        {
            parameter.Set(next);
            value.Text = format();
            refresh();
        };
        return () =>
        {
            if (parameter.PendingPosition(knob.Dragging, knob.Value) is double next) knob.Value = next;
            if (!knob.Dragging) value.Text = format();
        };
    }
}
