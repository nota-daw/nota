// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text;

namespace Nota.Application.Controllers;

/// <summary>MiniLab 3 two-line DAW display. All times are monotonic milliseconds.</summary>
public sealed class MiniLabDisplay
{
    // Protocol and hardware checks in specs/130-minilab-3/research.md.
    private static readonly byte[] Connect = [0xF0, 0, 0x20, 0x6B, 0x7F, 0x42, 2, 2, 0x40, 0x6A, 0x21, 0xF7];
    private static readonly byte[] Disconnect = [0xF0, 0, 0x20, 0x6B, 0x7F, 0x42, 2, 2, 0x40, 0x6A, 0x20, 0xF7];
    private bool _connected;
    private long _nextSend, _until;
    private (string Top, string Bottom) _focus = ("", "");
    private (string Top, string Bottom) _detail;
    private (string Top, string Bottom)? _sent;

    public void Focus(string top, string bottom)
    {
        if (_focus == (top, bottom)) return;
        _focus = (top, bottom);
        _until = 0;
    }

    public void ShowValue(string label, string parameter, double value, long now)
    {
        int percent = (int)Math.Round(Math.Clamp(value, 0, 1) * 100);
        _detail = (label, parameter.Length == 0 ? $"{percent}%" : $"{parameter} {percent}%");
        _until = now + 1500;
    }

    public void Update(long now, Func<byte[], bool> send)
    {
        if (now < _nextSend) return;
        if (!_connected)
        {
            _connected = send(Connect);
            _nextSend = now + (_connected ? 100 : 1000);
            return;
        }
        var lines = now < _until ? _detail : _focus;
        if (_sent == lines) return;
        byte[] message = [0xF0, 0, 0x20, 0x6B, 0x7F, 0x42, 4, 2, 0x60,
            1, .. Line(lines.Top), 0, 2, .. Line(lines.Bottom), 0xF7];
        if (send(message)) _sent = lines;
        _nextSend = now + 50;
    }

    private static byte[] Line(string value)
    {
        // SysEx data is seven-bit. Keep control characters out of the field separators.
        var bytes = Encoding.ASCII.GetBytes(value[..Math.Min(16, value.Length)]);
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] is < 32 or 127) bytes[i] = 32;
        return bytes;
    }

    public void Release(Func<byte[], bool> send)
    {
        if (_connected) send(Disconnect);
        _connected = false;
        _sent = null;
        _nextSend = _until = 0;
    }
}
