// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Tools;

/// <summary>What the Assistant may do with custom devices (specs/127 T104, FR-021a): read the
/// DSP library and a device's script, check a script, and leave a DRAFT for a device. A draft
/// never runs: the user applies it from the device's editor. Nothing here applies or trusts.</summary>
public interface ICustomDeviceAuthoring
{
    /// <summary>The DSP library for audio effects: functions, their arguments and defaults.</summary>
    IReadOnlyList<DspLibraryEntry> Library();
    CustomDeviceScript Read(int trackId, int deviceIndex);
    /// <summary>Problems in a script, first first; empty when the device can run it.</summary>
    IReadOnlyList<string> Check(string source);
    /// <summary>Leave a draft for a device; throws with line and column when it does not compile.</summary>
    void Draft(int trackId, int deviceIndex, string source, string by, string request);
    /// <summary>The boxes a device patch of a kind (audioEffect, midiEffect, instrument) is made of.</summary>
    IReadOnlyList<PatchBlockEntry> PatchBlocks(string kind);
}

/// <summary>A device patch box: its ports as "name: audio|control|midi" (with "= default" when it has one).</summary>
public sealed record PatchBlockEntry(string Type, string Title, string Group, IReadOnlyList<string> Inputs,
    IReadOnlyList<string> Outputs, string Description);

public sealed record DspLibraryEntry(string Name, string Family, IReadOnlyList<string> Args, int Outputs, string Description);

public sealed record CustomDeviceScript(int TrackId, int DeviceIndex, string? Source, string? Draft, string State,
    IReadOnlyList<string> Params);
