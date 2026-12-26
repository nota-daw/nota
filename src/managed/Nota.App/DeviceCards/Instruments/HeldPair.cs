// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;

namespace Nota.App;

/// <summary>Two values that one hand moves: what a graph calls when the drag begins, when it ends, and when Esc
/// puts both back.</summary>
internal static class HeldPair
{
    public static (Action Begin, Action End, Action PutBack) Of(string a, string b, Func<string, float> get, Action<string, float> set,
        Action<string> begin, Action<string> end, Action refresh)
    {
        var found = (A: 0f, B: 0f);
        return (() => { found = (get(a), get(b)); begin(a); begin(b); }, () => { end(a); end(b); },
            () => { set(a, found.A); set(b, found.B); refresh(); });
    }
}
