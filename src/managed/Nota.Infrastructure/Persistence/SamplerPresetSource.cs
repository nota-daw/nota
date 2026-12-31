// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Infrastructure;

internal static class SamplerPresetSource
{
    internal static PresetSamplerSource? Capture(AudioIo audio, SampleProvenance samples, in SamplerInfo sampler)
    {
        if (sampler.SampleId == 0 || !audio.TryGetSampleInfo(sampler.SampleId, out var info)) return null;
        float[] pcm = audio.ReadSample(sampler.SampleId);
        return !BundleContent.IsWhole(pcm, info) ? null : new(samples.GetName(sampler.SampleId), sampler.RootNote,
            BundleContent.WavSampleRate(info.SampleRate), info.Channels, Convert.ToBase64String(MemoryMarshal.AsBytes(pcm.AsSpan())));
    }

    internal static string Apply(PresetDocument preset, Track track, EditHistory history, SampleProvenance samples, bool undoable)
    {
        if (preset.StateBase64.Length == 0) return "";
        byte[] state;
        try { state = Convert.FromBase64String(preset.StateBase64); }
        catch (FormatException) { return Loc.T("device.sampler.invalid_preset_state"); }
        if (state.Length < 24) return Loc.T("device.sampler.invalid_preset_state");

        if (undoable) history.BeginGroup();
        try
        {
            var devices = track.Devices;
            if (preset.SamplerSource is { } source)
            {
                string? path = Prepare(source);
                if (path is null || !track.SetSamplerSample(path, source.RootNote))
                    return Loc.F("persistence.preset.couldnt_load_the_sample", source.Name);
                if (track.TryGetSamplerInfo(out var loaded))
                {
                    samples.RememberSample(loaded.SampleId, path, keepBundleCopy: true);
                    if (source.Name.Length > 0) samples.SetName(loaded.SampleId, source.Name);
                }

                // Replacing a source publishes a new instrument. The preceding
                // graph checkpoint already owns the complete old patch.
                devices.SetPluginState(-1, state);
            }
            else if (undoable)
            {
                int count = devices.GetPluginParameterCount(-1);
                for (int i = 0; i < count; i++)
                    if (PresetService.TrySamplerPresetParam(true, preset.NamedParams, devices.GetPluginParameterId(-1, i), out float value))
                        devices.SetPluginParameter(-1, i, value);
                track.SetInstrumentStateUndoable(SamplerSliceProgram.Read(state).Encode());
            }
            else
                devices.SetPluginState(-1, state);
            return "";
        }
        finally { if (undoable) history.EndGroup(); }
    }

    internal static string ApplyToChain(PresetDocument preset, Nota.Engine.ChainInstrument instrument,
        Nota.Application.Samples.SampleProvenance samples, Action<Nota.Engine.ChainInstrument>? onReplaced = null)
    {
        byte[] state;
        try { state = Convert.FromBase64String(preset.StateBase64); }
        catch (FormatException) { return Loc.T("device.sampler.invalid_preset_state"); }
        if (state.Length < 24) return Loc.T("device.sampler.invalid_preset_state");

        if (preset.SamplerSource is { } source)
        {
            string? path = Prepare(source);
            if (path is null || instrument.ReplaceSamplerSample(path, source.RootNote) is not { } replacement)
                return Loc.F("persistence.preset.couldnt_load_the_sample", source.Name);
            if (source.Name.Length > 0 && replacement.TryGetSamplerInfo(out var loaded))
                samples.SetName(loaded.SampleId, source.Name);
            replacement.RestoreStateUndoable(state);
            onReplaced?.Invoke(replacement);
        }
        else
        {
            var target = instrument.Target;
            for (int i = 0; i < target.ParameterCount; i++)
                if (PresetService.TrySamplerPresetParam(true, preset.NamedParams, instrument.GetParameterId(i), out float value))
                    target.TrySetParameter(i, value);
            instrument.RestoreStateUndoable(SamplerSliceProgram.Read(state).Encode());
        }
        return "";
    }

    private static string? Prepare(PresetSamplerSource source)
    {
        try
        {
            if (source.Channels is < 1 or > 64 || source.SampleRate is < 1 or > 768000) return null;
            byte[] data = Convert.FromBase64String(source.PcmBase64);
            int frameBytes = sizeof(float) * source.Channels;
            if (data.Length == 0 || data.Length % frameBytes != 0) return null;
            string hash = Convert.ToHexString(SHA256.HashData(data));
            string path = Path.Combine(NotaPaths.SubDir("sampler-preset-samples"),
                FormattableString.Invariant($"{source.SampleRate}-{source.Channels}-{hash}.wav"));
            if (!File.Exists(path))
                BundleContent.WriteAtomic(path, tmp =>
                {
                    using var writer = new WavWriter(tmp, source.SampleRate, source.Channels, WavBitDepth.Float32);
                    writer.WriteFrames(MemoryMarshal.Cast<byte, float>(data.AsSpan()).ToArray(), data.Length / frameBytes);
                });
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return null;
        }
    }
}
