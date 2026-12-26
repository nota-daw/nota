// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Devices;

/// <summary>The readings of the last few seconds by when they were taken, so a graph of them keeps its time
/// scale however often it is fed, and shows a gap where it was not fed because it was hidden.</summary>
/// <param name="seconds">How far back the graph goes.</param>
public sealed class RecentReadings<T>(double seconds)
{
    /// <summary>A longer silence between two readings is a gap: the graph was hidden, not the window busy.</summary>
    public const double Gap = 0.5;

    private readonly Queue<(double At, T Value)> _kept = new();

    public int Count => _kept.Count;
    public T? Last { get; private set; }

    /// <param name="now">Seconds on a clock that only goes forward.</param>
    public void Add(double now, T value)
    {
        while (_kept.TryPeek(out var oldest) && now - oldest.At > seconds) _kept.Dequeue();
        _kept.Enqueue((now, value));
        Last = value;
    }

    public void Clear()
    {
        _kept.Clear();
        Last = default;
    }

    /// <summary>Each reading, oldest first: where it is on the graph (0 the oldest edge, 1 now) and whether the
    /// one before it is too long ago to be joined to it.</summary>
    public IEnumerable<(double X, T Value, bool Apart)> At(double now)
    {
        double? before = null;
        foreach (var (at, value) in _kept)
        {
            double x = 1 - (now - at) / seconds;
            if (x < 0) continue;
            yield return (x, value, before is not { } b || at - b > Gap);
            before = at;
        }
    }
}
