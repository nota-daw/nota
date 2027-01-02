// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>The sources of the open project's custom devices (specs/127 step 4), for the
/// project store. Keyed by the program's fingerprint, which each device's state names, so a
/// device finds its source again after a project opens or an undo.</summary>
public interface IProjectCustomDevices
{
    /// <summary>Program fingerprint → DSP script, for every custom device in the project now.</summary>
    IReadOnlyDictionary<string, string> Capture();

    /// <summary>Bundle only the resources needed by the selected tracks, including rack devices.</summary>
    CustomDeviceSources CaptureTracks(IReadOnlySet<int> trackIds);

    /// <summary>Restore template resources only for the newly inserted tracks.</summary>
    void ApplyTracks(IReadOnlySet<int> trackIds, CustomDeviceSources resources);

    /// <summary>The project that opened carries these; its devices are given their programs
    /// (a source this Nota has not allowed stays off until trusted, FR-014).</summary>
    void Apply(IReadOnlyDictionary<string, string> sources);

    /// <summary>Sample fingerprint → the audio file's bytes, for every sample a Custom
    /// instrument's state names now (specs/127 step 6).</summary>
    IReadOnlyDictionary<string, byte[]> CaptureSamples() => new Dictionary<string, byte[]>();

    /// <summary>The samples a project that is opening carries; called before <see cref="Apply"/>.</summary>
    void ApplySamples(IReadOnlyDictionary<string, byte[]> samples) { }

    /// <summary>The script and samples one custom device's state names, for a preset; null when
    /// it has no script.</summary>
    CustomDeviceSources? CaptureDevice(int trackId, int deviceIndex, int chain) => null;
}

/// <summary>A custom device's script (program fingerprint → stored source) and samples (sample
/// fingerprint → audio file), as <see cref="IProjectCustomDevices"/> captures and applies them.</summary>
public sealed record CustomDeviceSources(
    IReadOnlyDictionary<string, string> Scripts, IReadOnlyDictionary<string, byte[]> Samples);
