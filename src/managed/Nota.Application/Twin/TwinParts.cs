// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Twin's part edits (specs/055 FR-075, US9-4): copy one part onto the other, swap them, or
// load a preset's sound into one part. A part is every param under "lo." or "up." — both sides,
// the matrix, the effects, the voice settings — so an edit remaps ids between the two prefixes
// and writes them as one undo step (TwinSides.Write). The patch-wide params (mode, split key,
// share, voices, pad, sequencer) stay, except that loading into Upper of a Single patch turns
// it to Layer, with the current sound as Lower.

using System.Collections.Generic;
using Nota.Application.Localization;

using Nota.Engine;

namespace Nota.Application.Twin;

public static class TwinParts
{
    public enum Edit { CopyLowerToUpper, CopyUpperToLower, Swap }

    private const string Lo = "lo.", Up = "up.";

    private static Dictionary<string, int> Index(InstrumentEdit instrument)
    {
        int n = instrument.Count;
        var index = new Dictionary<string, int>(n);
        for (int i = 0; i < n; i++) index[instrument.Id(i)] = i;
        return index;
    }

    /// <summary>Copies or swaps the parts of the track's Twin. Returns how many params it wrote
    /// (0 = not a Twin).</summary>
    public static int Apply(InstrumentEdit instrument, Edit edit)
    {
        if (instrument.Kind != TwinSides.Kind) return 0;
        var index = Index(instrument);
        var writes = new List<(int Index, float Value)>();
        foreach (var (id, il) in index)
        {
            if (!id.StartsWith(Lo, System.StringComparison.Ordinal) || !index.TryGetValue(Up + id[Lo.Length..], out var iu)) continue;
            float vl = instrument.Get(il), vu = instrument.Get(iu);
            if (edit != Edit.CopyUpperToLower) writes.Add((iu, vl));
            if (edit != Edit.CopyLowerToUpper) writes.Add((il, vu));
        }
        if (writes.Count == 0) return 0;
        instrument.WriteParameters(writes.ToArray());
        return writes.Count;
    }

    /// <summary>Loads a Twin preset's sound — its Lower part, by param id — into <paramref name="part"/>
    /// ("lo" / "up"); a param the preset doesn't name goes to its default. Loading into Upper of a
    /// Single patch switches it to Layer. One undo step; returns "" or a user-facing warning.</summary>
    public static string LoadIntoPart(InstrumentEdit instrument, IReadOnlyDictionary<string, float> preset, string part)
    {
        if (instrument.Kind != TwinSides.Kind) return Loc.T("device.twin.not_a_nota_twin");
        if (part is not ("lo" or "up")) return Loc.T("device.twin.unknown_part");
        var index = Index(instrument);
        string to = part + ".";
        var writes = new List<(int Index, float Value)>();
        foreach (var (id, ti) in index)
        {
            if (!id.StartsWith(to, System.StringComparison.Ordinal)) continue;
            string src = Lo + id[to.Length..];
            writes.Add((ti, preset.TryGetValue(src, out var v) ? v : instrument.Default(ti)));
        }
        if (part == "up" && index.TryGetValue("mode", out var mi) && instrument.Get(mi) < 0.25f)
            writes.Add((mi, 0.5f));
        instrument.WriteParameters(writes.ToArray());
        return "";
    }
}
