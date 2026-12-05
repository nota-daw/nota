// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Which grid a Pattern row shows for one clip (specs/122 R2, R3). Clips have no lasting id, so
// a row remembers one resolution per track and pitch; a clip whose notes don't sit on it gets
// the coarsest resolution they do sit on instead. Nothing here moves a note.

namespace Nota.Presentation.Pattern;

public static class ResolutionDetector
{
    /// <summary>The coarsest resolution every start fits, or <see cref="StepResolution.Default"/>
    /// when none does (the strays then show as off-grid). Empty input gives null.</summary>
    public static StepResolution? Detect(IReadOnlyCollection<double> starts)
    {
        if (starts.Count == 0) return null;
        foreach (var r in StepResolution.DetectOrder)
        {
            bool fits = true;
            foreach (double b in starts) if (!r.OnGrid(b)) { fits = false; break; }
            if (fits) return r;
        }
        return StepResolution.Default;
    }

    /// <summary>The resolution a row uses for the opened clip: the remembered one when the row's
    /// notes fit it (or it has none), else the detected one; an empty row with nothing remembered
    /// takes the last pick, else the default.</summary>
    public static StepResolution Choose(StepResolution? remembered, IReadOnlyCollection<double> starts, StepResolution? lastPicked)
    {
        if (starts.Count == 0) return remembered ?? lastPicked ?? StepResolution.Default;
        if (remembered is not null)
        {
            bool fits = true;
            foreach (double b in starts) if (!remembered.OnGrid(b)) { fits = false; break; }
            if (fits) return remembered;
        }
        return Detect(starts) ?? StepResolution.Default;
    }
}
