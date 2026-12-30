// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Typed values over engine parameters (specs/035). ValueEntry, which takes the typing, is in Nota.UI.

using System;

namespace Nota.App;

internal static class ParamFields
{
    /// <summary>An instrument parameter (index <paramref name="pi"/>, id <paramref name="id"/>).</summary>
    public static ValueField Instrument(InstrumentCardEditing edit, int pi, string id, string name, Func<double, string> text, Action? after = null)
        => new(name, () => edit.Get(pi), text, v => edit.Set(pi, (float)Math.Clamp(v, 0, 1)),
            () => edit.Begin(id),
            () => edit.End(id),
            edit.Default(pi)) { After = after };
}
