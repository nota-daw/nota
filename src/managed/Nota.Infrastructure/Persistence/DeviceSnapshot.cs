// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The sound a device had before presets were tried on it (specs/159). It is held as a preset in
// memory, so it comes back through the same path as a saved one, together with the preset name
// and the values that preset was loaded with: a changed sound returns as changed.

using Nota.Application.Editing;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Infrastructure;

internal sealed class DeviceSnapshot : IDeviceSnapshot
{
    private const int GrainKind = 10;
    private readonly Track _track;
    private readonly PresetSurfaceKind _surface;
    private readonly int _index;
    private readonly PresetDocument _sound;
    private readonly PresetTagData? _tag;
    private readonly long _sampleId;
    private readonly EditHistory _history;
    private readonly SampleProvenance _samples;
    private readonly IProjectCustomDevices? _custom;

    private DeviceSnapshot(Track track, PresetSurfaceKind surface, int index, PresetDocument sound,
        EditHistory history, SampleProvenance samples, IProjectCustomDevices? custom)
    {
        (_track, _surface, _index, _sound, _history, _samples, _custom) = (track, surface, index, sound, history, samples, custom);
        _tag = track.Devices.GetPresetTagInfo(track.Devices.GetPresetTag(surface, index));
        _sampleId = SampleId();
    }

    internal static DeviceSnapshot? Take(Track track, PresetSurfaceKind surface, int index, AudioIo audio,
        EditHistory history, SampleProvenance samples, IProjectCustomDevices? custom)
    {
        if (!track.IsAvailable) return null;
        // A Rhythm kit replaces the voices' samples, which a preset does not hold.
        if (surface == PresetSurfaceKind.Instrument && track.Devices.InstrumentKind == RhythmModel.Kind) return null;
        var sound = surface == PresetSurfaceKind.MidiEffect
            ? PresetService.CaptureMidiEffect(track, index, "", custom)
            : PresetService.Capture(track, audio, samples, surface == PresetSurfaceKind.Instrument ? -1 : index, "", custom, sampleData: false);
        return sound is null ? null : new DeviceSnapshot(track, surface, index, sound, history, samples, custom);
    }

    // The Sampler's sample is not copied, and a Grain with no sample file (its own pad) can't be given
    // that back: such a sound returns only while its sample is still there.
    private long SampleId() => _surface != PresetSurfaceKind.Instrument ? 0 : _track.Devices.InstrumentKind switch
    {
        SamplerModel.Kind => _track.TryGetSamplerInfo(out var sampler) ? sampler.SampleId : 0,
        GrainKind when string.IsNullOrEmpty(_sound.GrainSample) => _track.TryGetGrainInfo(out var grain) ? grain.SampleId : 0,
        _ => 0,
    };

    public bool CanRestore => _track.IsAvailable && SampleId() == _sampleId;

    public string Restore(Mixer mixer) => PresetEdit.ApplyWhole(_track, mixer, _history, _surface, _index, _tag?.Id ?? "", _tag?.Name ?? "",
        ApplySound, _tag?.Loaded);

    private string ApplySound()
    {
        string warn = PresetService.ApplyInPlace(_sound, _track, _history, _samples, _surface == PresetSurfaceKind.Instrument ? -1 : _index, _custom);
        // A preset without a program leaves the one that is loaded. This sound had none.
        if (warn.Length == 0 && _surface == PresetSurfaceKind.Instrument && _track.Devices.InstrumentKind == MosaicModel.Kind
            && string.IsNullOrEmpty(_sound.MosaicProgram) && _track.GetMosaicProgram().Length > 0)
            _track.SetMosaicProgram("");
        return warn;
    }
}
