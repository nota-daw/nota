// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

/// <summary>A script or user tool embedded in a project (specs/127, format v38).</summary>
public sealed record ProjectScript(
    Guid Id, string Kind, string Name, string Source, int Version, string Author, string Description,
    bool Enabled, string? DraftSource = null, string? DraftBy = null, string? DraftRequest = null);

/// <summary>The open project's scripts, for the project store: what to write on save and
/// where to put what a project brings on open (it stays off until trusted, FR-014).</summary>
public interface IProjectScripts
{
    IReadOnlyList<ProjectScript> Capture();

    /// <summary>The project that opened carries these (empty for one that has none).</summary>
    void Apply(IReadOnlyList<ProjectScript> items);
}
