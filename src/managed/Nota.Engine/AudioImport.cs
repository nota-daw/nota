// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Decodes a source file in blocks. Drive the job serially on a worker thread.</summary>
public sealed class AudioImport : IDisposable
{
    private readonly AudioImportHandle _handle;

    private AudioImport(string path, IntPtr address)
    {
        Path = path;
        _handle = new AudioImportHandle(address);
    }

    public string Path { get; }

    internal AudioImportHandle Handle
    {
        get { ObjectDisposedException.ThrowIf(_handle.IsClosed, this); return _handle; }
    }

    /// <summary>Open a job, or return null if the source cannot be opened.</summary>
    public static AudioImport? Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        IntPtr address = NativeMethods.AudioImportOpen(path);
        return address == IntPtr.Zero ? null : new AudioImport(path, address);
    }

    public AudioImportStatus GetStatus()
    {
        EngineException.Check(NativeMethods.AudioImportInfo(Handle, out var info), nameof(GetStatus));
        return new AudioImportStatus(info.Channels, info.SampleRate, info.TotalFrames, info.DecodedFrames, info.Done != 0);
    }

    /// <summary>Decode up to <paramref name="maxFrames"/> frames serially on a worker thread.
    /// Returns frames decoded, 0 when complete, or a negative value on failure.</summary>
    public int Step(long maxFrames) => NativeMethods.AudioImportStep(Handle, maxFrames);

    public int ReadPeaks(float[] minMax, int maxPoints) =>
        NativeMethods.AudioImportPeaks(Handle, minMax, Math.Min(maxPoints, minMax.Length / 2));

    public float[] ReadPeakTable()
    {
        var handle = Handle;
        long length = NativeMethods.AudioImportPeakTable(handle, null, 0);
        if (length <= 0) return [];
        var table = new float[length];
        NativeMethods.AudioImportPeakTable(handle, table, length);
        return table;
    }

    public bool SeedPeakTable(float[] table) => NativeMethods.AudioImportSeedPeakTable(Handle, table, table.Length) != 0;
    public double DetectTempo() => NativeMethods.AudioImportDetectTempo(Handle);

    public SampleAnalysis? Analyze() => NativeMethods.AudioImportAnalyze(Handle, out var analysis) == EngineResult.Ok
        ? AudioMedia.ToAnalysis(analysis) : null;

    public void Dispose() => _handle.Dispose();
}

/// <summary>The source format and current decode progress.</summary>
public readonly record struct AudioImportStatus(int Channels, double SampleRate, long TotalFrames, long DecodedFrames, bool IsDone);

internal sealed class AudioImportHandle : SafeHandle
{
    internal AudioImportHandle(IntPtr value) : base(IntPtr.Zero, ownsHandle: true) => SetHandle(value);

    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        NativeMethods.AudioImportClose(handle);
        return true;
    }
}
