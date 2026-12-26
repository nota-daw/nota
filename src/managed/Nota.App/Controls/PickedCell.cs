// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;

namespace Nota.App;

/// <summary>Which cell of a strip is picked, and how it shows. It rises. A card repaints its strips on every tick, so the shadow is
/// bound only when the pick moves: binding it again draws the cell again.</summary>
internal static class PickedCell
{
    /// <summary>The index of the nearest of <paramref name="values"/>, or −1 when none is within 0.02.</summary>
    public static int NearestExact(float v, float[] values)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++) if (Math.Abs(values[i] - v) < Math.Abs(values[best] - v)) best = i;
        return Math.Abs(values[best] - v) < 0.02f ? best : -1;
    }

    private static readonly AttachedProperty<bool> LiftedProperty = AvaloniaProperty.RegisterAttached<Border, bool>(nameof(Lift), typeof(PickedCell));

    public static void Lift(Border cell, bool picked)
    {
        if (cell.GetValue(LiftedProperty) == picked) return;
        cell.SetValue(LiftedProperty, picked);
        if (picked) cell.BindResource(Border.BoxShadowProperty, "Shadow.Lifted");
        else cell.BoxShadow = default;
    }
}
