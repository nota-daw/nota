// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Devices;

public sealed class AuroraModulation(Func<string, float> read, int sourceCount, IReadOnlyList<string> destinations)
{
    // Where a modulator actually lands: its strongest route in the matrix, or the
    // filter it is wired to by the fixed amounts. One that goes nowhere says so.
    public string LfoDest(int src)
    {
        int best = -1; double mag = 0.02;
        for (int d = 0; d < destinations.Count; d++)
        {
            double a = Math.Abs(read($"mtx{src}_{d}") - 0.5) * 2;
            if (a > mag) { mag = a; best = d; }
        }
        string fixedId = src == 2 ? "fil1lfo" : "fil2lfo";
        double fixedAmt = Math.Abs(read(fixedId) - 0.5) * 2;
        if (fixedAmt > mag) return $"→ Filter {(src == 2 ? 1 : 2)}";
        return best < 0 ? "unrouted" : "→ " + destinations[best];
    }
    public string EnvDest(int src)
    {
        var hits = new List<string>(2);
        for (int d = 0; d < destinations.Count; d++)
            if (Math.Abs(read($"mtx{src}_{d}") - 0.5) * 2 > 0.02) hits.Add(destinations[d]);
        if (src == 1)
        {
            if (Math.Abs(read("fil1env") - 0.5) * 2 > 0.02 && !hits.Contains("Cutoff")) hits.Add("Cutoff");
            else if (Math.Abs(read("fil2env") - 0.5) * 2 > 0.02 && !hits.Contains("Cutoff")) hits.Add("Cutoff");
        }
        if (src == 0) return "→ Amp";
        return hits.Count == 0 ? "unrouted" : "→ " + string.Join(" · ", hits);
    }
    public int RouteCount()
    {
        int n = 0;
        for (int s = 0; s < sourceCount; s++)
            for (int d = 0; d < destinations.Count; d++)
                if (Math.Abs(read($"mtx{s}_{d}") - 0.5) > 0.01) n++;
        return n;
    }
}
