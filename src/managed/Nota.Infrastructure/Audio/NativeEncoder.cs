// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>Adapts the engine's encoders to the exporter's PCM depth and stereo output settings.</summary>
public sealed class NativeEncoder : IDisposable
{
    private readonly AudioEncoder _encoder;

    public NativeEncoder(string path, int sampleRate, int channels, WavBitDepth depth, bool dither = false)
    {
        if (channels != 2)
            throw new NotSupportedException("Native encoders are stereo-only (export).");
        if (depth == WavBitDepth.Float32)
            throw new NotSupportedException("FLAC has no 32-bit float target.");
        _encoder = AudioEncoder.OpenFlac(path, sampleRate, depth == WavBitDepth.Pcm16 ? 16 : 24, dither);
    }

    public NativeEncoder(string path, int sampleRate, int channels, int bitrateKbps)
    {
        if (channels != 2)
            throw new NotSupportedException("Native encoders are stereo-only (export).");
        _encoder = AudioEncoder.OpenMp3(path, sampleRate, bitrateKbps);
    }

    public void WriteFrames(float[] interleaved, int frames) => _encoder.Write(interleaved, frames);
    public void Close() => _encoder.Close();
    public void Discard() => _encoder.Discard();
    public void Dispose() => _encoder.Dispose();
}
