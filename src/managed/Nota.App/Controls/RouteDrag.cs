// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nota.App;

/// <summary>A drag up or down on a cell of a patch matrix: the depth of one route, held by its source and
/// destination, since the grid may re-order under it. A press on an empty cell makes the route, and Esc takes
/// it away again.</summary>
/// <param name="depth">The route's depth, −1..1; null when there is none.</param>
internal sealed class RouteDrag(Control matrix, Func<int, int, float?> depth, Action<int, int, float> set, Action<int, int> remove,
    Action<int, int> begin, Action<int, int> end)
{
    private const float NewDepth = 0.5f;
    private ValueGrab? _grab;
    private (int Source, int Destination) _route;
    private double _y, _depth;

    public bool Held => _grab is { Held: true };

    public void Press(PointerPressedEventArgs e, int source, int destination)
    {
        _grab ??= new ValueGrab(matrix, Ended);
        float? found = depth(source, destination);
        if (!_grab.Take(e, () => PutBack(found))) return;
        (_route, _y, _depth) = ((source, destination), e.GetPosition(matrix).Y, found ?? NewDepth);
        begin(source, destination);
        if (found is null) set(source, destination, NewDepth);
    }

    public void Move(PointerEventArgs e)
    {
        if (!Held) return;
        double y = e.GetPosition(matrix).Y;
        bool fine = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Shift)) != 0;
        _depth = Math.Clamp(_depth + (_y - y) / (fine ? 1000.0 : 100.0), -1, 1);
        _y = y;
        set(_route.Source, _route.Destination, (float)Math.Round(_depth * 100) / 100f);
    }

    public void LetGo() => _grab?.LetGo();

    private void PutBack(float? found)
    {
        if (found is { } was) set(_route.Source, _route.Destination, was);
        else remove(_route.Source, _route.Destination);
    }

    private void Ended()
    {
        end(_route.Source, _route.Destination);
        matrix.InvalidateVisual();
    }
}
