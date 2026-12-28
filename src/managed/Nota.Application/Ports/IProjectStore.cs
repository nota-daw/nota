// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>Transport values the App owns, passed across the persistence boundary
/// so the on-disk model stays UI-framework-free. <paramref name="Key"/> is the project key
/// as a <see cref="Samples.MusicalKey.Code"/> (−1 = none set). <paramref name="PanLawLegacy"/> marks a
/// project made before the pan law (specs/006); it only drives the Mixer's OLDER PROJECT badge.</summary>
public readonly record struct TransportState(double Bpm, double MasterVolume, bool MetronomeOn, bool LoopOn,
    int TimeSigNumerator = 4, int TimeSigDenominator = 4, int Key = -1, bool PanLawLegacy = false);

/// <summary>Outcome of loading a project: the transport to restore + any items that
/// were downgraded/skipped (referential-integrity warnings).</summary>
public readonly record struct ProjectLoadResult(TransportState Transport, IReadOnlyList<string> Warnings)
{
    /// <summary>Hosted-plugin identifiers the project uses that aren't installed (distinct).</summary>
    public IReadOnlyList<string> MissingPlugins { get; init; } = [];
    /// <summary>A #568 tempo map in the file went outside 20–300 BPM and was limited on open
    /// (specs/099): the app says so once. Saving drops the flag.</summary>
    public bool TempoClamped { get; init; }
}

/// <summary>Resets the active project state before loading another project into the engine.</summary>
public sealed record ProjectReset(Action Run);

/// <summary>Save/load of the <c>.nota</c> project bundle. Hides the on-disk document
/// model and the engine-capture/apply mechanics behind a use-case surface.</summary>
public interface IProjectStore
{
    /// <summary>Captures the engine + transport into <paramref name="dir"/>. Returns
    /// warnings for anything unsupported/skipped.</summary>
    IReadOnlyList<string> Save(TransportState transport, string dir);

    /// <summary>Loads a bundle and applies it to a reset engine. Returns the transport
    /// to restore + downgrade warnings.</summary>
    ProjectLoadResult Load(string dir);

    /// <summary>A comparable snapshot of the project's current state (the serialized
    /// manifest, nothing written to disk). Two equal fingerprints mean no change —
    /// used to detect unsaved edits.</summary>
    string Fingerprint(TransportState transport);

    /// <summary>The open project's lasting identity (specs/124 R8): the <c>uid</c> in its
    /// <c>project.json</c>, kept by Save As and moves. Null for a project not saved yet, until its
    /// first save gives it one.</summary>
    string? ProjectUid { get; }

    /// <summary>A new, unsaved project replaces the open one: it has no identity yet.</summary>
    void ForgetProject();
}
