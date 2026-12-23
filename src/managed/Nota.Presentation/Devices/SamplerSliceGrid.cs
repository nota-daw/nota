// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;

namespace Nota.Presentation.Devices;

public static class SamplerSliceGrid
{
    public static long[] Frames(bool beats, double amount, double bpm, double sampleRate, long from, long to)
    {
        if (from >= to || amount <= 0 || (beats && bpm <= 0)) return [];
        int count = beats ? SamplerSliceProgram.MaxSlices : (int)amount;
        var cuts = new List<long>();
        for (int i = 1; i < count; i++)
        {
            double offset = beats ? i * sampleRate * (60 / bpm) * (4 / amount) : i * (to - from) / amount;
            long frame = from + (long)Math.Round(offset);
            if (frame >= to) break;
            if (frame > from) cuts.Add(frame);
        }
        return cuts.ToArray();
    }
}
