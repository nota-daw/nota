// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application.Controllers;

/// <summary>Temporary bank A colors, one cache per MiniLab main port (spec 130).</summary>
public sealed class MiniLabLights
{
    // DAW mode, temporary pad addresses 0x04..0x0B. No program writes.
    // https://gist.github.com/Janiczek/04a87c2534b9d1435a1d8159c742d260
    private static byte[] Color(int pad, byte red, byte green, byte blue) =>
        [0xF0, 0, 0x20, 0x6B, 0x7F, 0x42, 2, 2, 0x16, (byte)(pad + 3), red, green, blue, 0xF7];

    private static readonly byte[][] Active =
    [
        Color(4, 127, 48, 0), Color(5, 127, 127, 127), Color(6, 0, 127, 0), Color(7, 127, 0, 0)
    ];
    private static readonly byte[][] Dim = Enumerable.Range(4, 4).Select(p => Color(p, 3, 3, 3)).ToArray();
    private static readonly byte[][] Neutral = Enumerable.Range(4, 4).Select(p => Color(p, 25, 25, 25)).ToArray();
    private readonly bool?[] _sent = new bool?[4];
    private long _refreshAt;

    public void Update(bool playing, bool recording, bool loop, long nowMs, Func<byte[], bool> send)
    {
        // Pressing a pad or switching banks can erase a temporary color.
        bool refresh = nowMs >= _refreshAt;
        if (refresh) _refreshAt = nowMs + 1000;
        ReadOnlySpan<bool> desired = [loop, !playing, playing, recording];
        for (int i = 0; i < desired.Length; i++)
        {
            if (!refresh && _sent[i] == desired[i]) continue;
            _sent[i] = send(desired[i] ? Active[i] : Dim[i]) ? desired[i] : null;
        }
    }

    public void Release(Func<byte[], bool> send)
    {
        foreach (var message in Neutral) send(message);
        Array.Clear(_sent);
    }
}
