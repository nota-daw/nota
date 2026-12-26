// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Controllers;

/// <summary>Which controls an edit of the pins changed, so the others can keep what they hold.</summary>
public sealed class PinChanges
{
    private Dictionary<(string Profile, string Control), StoredTarget> _known = [];

    /// <summary>The controls whose pin was given, moved or taken away since the last call.</summary>
    public HashSet<(string Profile, string Control)> Read(IEnumerable<ControlPin> pins)
    {
        var was = _known;
        _known = [];
        foreach (var p in pins) _known.TryAdd((p.ProfileId, p.Control), p.Target);   // the first counts, as in PinOf
        return [.. was.Except(_known).Concat(_known.Except(was)).Select(p => p.Key)];
    }
}
