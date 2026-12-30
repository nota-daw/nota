// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Tools;

/// <summary>The scripts running now, for a window that has to wait for them. Nota.Scripting
/// implements it (ScriptHost).</summary>
public interface IScriptRuns
{
    /// <summary>A run is going on (Stop has something to stop).</summary>
    bool Busy { get; }
}
