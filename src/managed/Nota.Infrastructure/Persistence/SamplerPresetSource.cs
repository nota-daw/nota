// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

internal static class SamplerPresetSource
{
    internal static PresetSamplerSource? Capture(IAudioEngine engine, NotaSamplerInfo sampler)
    {
        if (sampler.SampleId == 0 || !engine.TryGetSampleInfo(sampler.SampleId, out var info)) return null;
        float[] pcm = engine.ReadSample(sampler.SampleId);
        return pcm.Length == 0 ? null : new(engine.SampleName(sampler.SampleId), sampler.RootNote,
            BundleContent.WavSampleRate(info), info.Channels, Convert.ToBase64String(MemoryMarshal.AsBytes(pcm.AsSpan())));
    }

    internal static string Apply(PresetDocument preset, IAudioEngine engine, int track, bool undoable)
    {
        if (preset.StateBase64.Length == 0) return "";
        byte[] state;
        try { state = Convert.FromBase64String(preset.StateBase64); }
        catch (FormatException) { return Loc.T("device.sampler.invalid_preset_state"); }
        if (state.Length < 24) return Loc.T("device.sampler.invalid_preset_state");

        if (undoable) engine.BeginUndoGroup();
        try
        {
            if (preset.SamplerSource is { } source)
            {
                string? path = Prepare(source);
                if (path is null || !engine.SetTrackSamplerSample(track, path, source.RootNote))
                    return Loc.F("persistence.preset.couldnt_load_the_sample", source.Name);
                if (source.Name.Length > 0 && engine.TryGetSamplerInfo(track, out var loaded))
                    engine.SetSampleName(loaded.SampleId, source.Name);

                // Replacing a source publishes a new instrument. The preceding
                // graph checkpoint already owns the complete old patch.
                engine.SetPluginState(track, -1, state);
            }
            else if (undoable)
            {
                for (int i = 0; i < engine.PluginParamCount(track, -1); i++)
                    if (PresetService.TrySamplerPresetParam(true, preset.NamedParams, engine.PluginParamId(track, -1, i), out float value))
                        engine.PluginParamSet(track, -1, i, value);
                engine.SetInstrumentStateUndoable(track, SamplerSliceProgram.Read(state).Encode());
            }
            else
                engine.SetPluginState(track, -1, state);
            return "";
        }
        finally { if (undoable) engine.EndUndoGroup(); }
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
