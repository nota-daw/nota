// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sf2Header — thin managed view over the single native SF2 parser (Sf2Reader.cpp / Sf2Inspect.cpp).
// Keeps the DTO types (Sf2Status, Sf2Preset, Sf2Header) with zero RIFF parsing in managed code.

using System;
using System.Collections.Generic;
using System.IO;
using Nota.Engine;

namespace Nota.Application.SoundFont;

public enum Sf2Status { Playable, Unsupported, Invalid, Missing }

public sealed record Sf2Preset(string Name, int Bank, int Program, int Index = -1)
{
    /// <summary>"000:001 Name" — how players usually list presets.</summary>
    public string Label => $"{Bank:000}:{Program:000} {Name}";
}

public sealed record Sf2Header(Sf2Status Status, string BankName, IReadOnlyList<Sf2Preset> Presets)
{
    private static Sf2Header Invalid => new(Sf2Status.Invalid, "", []);

    public static Sf2Header Read(string path)
    {
        if (string.IsNullOrEmpty(path)) return new(Sf2Status.Missing, "", []);
        return Parse(Sf2Native.Inspect(path));
    }

    public static Sf2Header Read(Stream s)
    {
        if (s is MemoryStream ms && ms.TryGetBuffer(out var seg))
            return Parse(Sf2Native.Inspect(seg.AsSpan()));
        using var copy = new MemoryStream();
        s.CopyTo(copy);
        return Parse(Sf2Native.Inspect(copy.ToArray()));
    }

    private static Sf2Header Parse(string text)
    {
        if (string.IsNullOrEmpty(text)) return Invalid;
        var status = Sf2Status.Invalid;
        string bankName = "";
        var presets = new List<Sf2Preset>();
        foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.StartsWith("status ", StringComparison.Ordinal))
            {
                var parts = raw.AsSpan(7).ToString().Split('\t', 2);
                if (parts.Length >= 1 && int.TryParse(parts[0], out int code) && Enum.IsDefined(typeof(Sf2Status), code))
                    status = (Sf2Status)code;
                if (parts.Length >= 2) bankName = Unescape(parts[1]);
            }
            else if (raw.StartsWith("preset ", StringComparison.Ordinal))
            {
                var parts = raw.AsSpan(7).ToString().Split('\t', 4);
                if (parts.Length == 4
                    && int.TryParse(parts[0], out int bank)
                    && int.TryParse(parts[1], out int program)
                    && int.TryParse(parts[2], out int index))
                    presets.Add(new Sf2Preset(Unescape(parts[3]), bank, program, index));
            }
        }
        return new(status, bankName, presets);
    }

    internal static string Unescape(string s) => s.IndexOf('%') < 0 ? s : Uri.UnescapeDataString(s);
}
