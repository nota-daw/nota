// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Devices;

/// <summary>Each open card takes its own snapshot, including the initial all-zero state.</summary>
public sealed class AuroraRefresh(int count, Func<int, float> read)
{
    private readonly float[] _snapshot = new float[count];
    private bool _primed;

    public bool ParametersMoved()
    {
        bool moved = !_primed;
        for (int i = 0; i < _snapshot.Length; i++)
        {
            float value = read(i);
            if (value == _snapshot[i]) continue;
            _snapshot[i] = value;
            moved = true;
        }
        _primed = true;
        return moved;
    }
}
