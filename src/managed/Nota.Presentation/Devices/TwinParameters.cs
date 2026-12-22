// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Devices;

// Indexes and write brackets belong to one card build, including its current rack target.
public sealed class TwinParameters
{
    private readonly Dictionary<string, int> _indices = new();
    private readonly Func<int, float> _read;
    private readonly Action<int, float> _write;
    private readonly Action<string> _begin, _end;

    public TwinParameters(int count, Func<int, string> id, Func<int, float> read,
        Action<int, float> write, Action<string> begin, Action<string> end)
    {
        for (int i = 0; i < count; i++) _indices[id(i)] = i;
        _read = read;
        _write = write;
        _begin = begin;
        _end = end;
    }

    public int Index(string id) => _indices.GetValueOrDefault(id, -1);
    public float Get(string id) => Index(id) is var i and >= 0 ? _read(i) : 0f;
    public void Begin(string id) { if (Index(id) >= 0) _begin(id); }
    public void End(string id) { if (Index(id) >= 0) _end(id); }

    public void Set(string id, float value)
    {
        if (Index(id) is var i and >= 0) _write(i, Math.Clamp(value, 0f, 1f));
    }

    public void Once(string id, float value)
    {
        Begin(id);
        try { Set(id, value); }
        finally { End(id); }
    }
}
