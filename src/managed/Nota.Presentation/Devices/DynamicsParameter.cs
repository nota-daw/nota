// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Devices;

/// <summary>One knob retains its parameter for the whole gesture. The body
/// supplies the mapping between the engine range and the knob position.</summary>
public sealed class DynamicsParameter(int parameter, Func<int, double> position,
    Action<int, double> set, Action<int> begin, Action<int> end)
{
    public void Begin() => begin(parameter);
    public void Set(double value) => set(parameter, value);
    public void End() => end(parameter);

    public double? PendingPosition(bool dragging, double displayed)
    {
        if (dragging) return null;
        double next = position(parameter);
        return Math.Abs(next - displayed) > 1e-4 ? next : null;
    }

    public static double Snap(double value, int steps)
        => steps > 1 ? Math.Round(value * (steps - 1)) / (steps - 1) : value;
}
