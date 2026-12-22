// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;

namespace Nota.Presentation.Devices;

public sealed class SamplerSliceSelection(long sampleId)
{
    public long Frame { get; private set; }

    public void Select(long frame) => Frame = frame;

    // A frame number is only meaningful within the sample that supplied it.
    public void Reconcile(long currentId, SamplerSliceProgram program, long start, long end)
    {
        if (Frame == 0) return;
        if (sampleId != 0 && currentId == sampleId && program.Enabled && Frame > start && Frame < end)
            foreach (var cut in program.Cuts)
                if (cut.Frame == Frame) return;
        Frame = 0;
    }
}
