// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using EngineAudioImport = Nota.Engine.AudioImport;
using EngineClipCollection = Nota.Engine.ClipCollection;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public IAudioImport? OpenAudioImport(string path)
    {
        ThrowIfDisposed();
        var job = EngineAudioImport.Open(path);
        return job is null ? null : new AudioImportAdapter(job);
    }

    public int AddImportedAudioClip(int trackId, IAudioImport import, double startBeat)
    {
        ThrowIfDisposed();
        if (import is not AudioImportAdapter adapter)
            throw new ArgumentException("Not a NotaEngine import.", nameof(import));
        int index = EngineClipCollection.AddImported(_engine, trackId, adapter.Import, startBeat);
        RememberClipSource(trackId, index, adapter.Import.Path);
        return index;
    }

    public double AutoWarpClipAtBpm(int trackId, int clipIndex, double bpm)
    {
        ThrowIfDisposed();
        return EngineClipCollection.AutoWarp(_engine, trackId, clipIndex, bpm);
    }

    private sealed class AudioImportAdapter(EngineAudioImport import) : IAudioImport
    {
        internal EngineAudioImport Import => import;
        public int Channels => import.GetStatus().Channels;
        public double SampleRate => import.GetStatus().SampleRate;
        public long TotalFrames => import.GetStatus().TotalFrames;
        public long DecodedFrames => import.GetStatus().DecodedFrames;
        public bool IsDone => import.GetStatus().IsDone;
        public int Step(long maxFrames) => import.Step(maxFrames);
        public int ReadPeaks(float[] outMinMax, int maxPoints) => import.ReadPeaks(outMinMax, maxPoints);
        public float[] ReadPeakTable() => import.ReadPeakTable();
        public bool SeedPeakTable(float[] table) => import.SeedPeakTable(table);
        public double DetectTempo() => import.DetectTempo();
        public Nota.Application.Samples.SampleAnalysis? Analyze() => import.Analyze().ToApplication();
        public void Dispose() => import.Dispose();
    }
}
