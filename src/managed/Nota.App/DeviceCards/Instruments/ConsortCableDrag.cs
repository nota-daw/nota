// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Nota.Engine;

namespace Nota.App;

/// <summary>A drag on Consort's patch matrix. A new cable and its depth are one undo step, and Esc leaves none.</summary>
internal sealed class ConsortCableDrag(EditHistory? history, Func<int, int, int> find, Func<int, int, float, bool> add, Action<int> remove,
    Func<int, string> depthId, Action<string> begin, Action<string> end, Action<string, float> write, Action refresh)
{
    private string? _depth;
    private bool _creating;

    public void Attach(ConsortPatchMatrix matrix)
    {
        matrix.GestureBegin += Begin;
        matrix.GestureEnd += (_, _) => End();
        matrix.DepthChanged += Move;
        matrix.Removed += Remove;
    }

    private void Begin(int source, int target)
    {
        int cable = find(source, target);
        _creating = cable < 0;
        if (_creating) history?.BeginGroup();
        else Hold(cable);
    }

    private void Hold(int cable)
    {
        _depth = depthId(cable);
        begin(_depth);
    }

    private void End()
    {
        if (_depth is not null) end(_depth);
        if (_creating) history?.EndGroup();
        (_depth, _creating) = (null, false);
    }

    private void Move(int source, int target, float depth)
    {
        int cable = find(source, target);
        if (cable >= 0)
        {
            write(depthId(cable), 0.5f + depth / 2);
            refresh();
        }
        else if (add(source, target, depth) && find(source, target) is var made and >= 0) Hold(made);
    }

    private void Remove(int source, int target)
    {
        if (_creating)
        {
            _creating = false;
            if (_depth is not null) end(_depth);   // the depth drawn so far belongs to the step that is taken back
            _depth = null;
            if (history?.CancelGroup() == true) { refresh(); return; }
        }
        if (find(source, target) is var cable and >= 0) remove(cable);
    }
}
