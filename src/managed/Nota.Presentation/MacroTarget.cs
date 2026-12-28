// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Presentation;

/// <summary>A parameter path within the rack supplied by the card, including instrument slot -1.</summary>
public readonly record struct MacroTarget(int Chain, int Device, int Parameter)
{
    public bool Matches(RackMapping mapping, int? macro = null)
        => mapping.Chain == Chain && mapping.Device == Device && mapping.Parameter == Parameter
            && (macro is null || macro == mapping.Macro);
}
