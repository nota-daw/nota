// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>An owned custom wavetable for Nota Aurora.</summary>
public sealed class AuroraWavetable : IDisposable
{
    private readonly AuroraTableHandle _handle;

    private AuroraWavetable(IntPtr address) => _handle = new AuroraTableHandle(address);

    internal AuroraTableHandle Handle
    {
        get { ObjectDisposedException.ThrowIf(_handle.IsClosed, this); return _handle; }
    }

    public static int Build(string path, out AuroraWavetable? table)
    {
        table = null;
        if (string.IsNullOrEmpty(path))
            return -5; // ErrArgs
        int result = NativeMethods.AuroraTableBuild(path, out IntPtr address);
        if (result == 0 && address != IntPtr.Zero)
            table = new AuroraWavetable(address);
        return result;
    }

    public static unsafe int FromFrames(float[] frames, int frameCount, string name, int origin, out AuroraWavetable? table)
    {
        table = null;
        if (frames is null || frameCount <= 0 || (long)frameCount * 2048 > frames.LongLength)
            return -5; // ErrArgs
        int result;
        IntPtr address;
        fixed (float* pointer = frames)
            result = NativeMethods.AuroraTableFromFrames(pointer, frameCount, name ?? "", origin, out address);
        if (result == 0 && address != IntPtr.Zero)
            table = new AuroraWavetable(address);
        return result;
    }

    public AuroraWavetableInfo GetInfo()
    {
        IntPtr address = Handle.DangerousGetHandle();
        if (address == IntPtr.Zero || NativeMethods.AuroraTableInfo(address, out var raw) == 0)
            return default;
        return ToInfo(raw);
    }

    public unsafe float[] ReadFrames()
    {
        IntPtr address = Handle.DangerousGetHandle();
        if (address == IntPtr.Zero)
            return [];
        long count = NativeMethods.AuroraTableFrames(address, null, 0);
        if (count <= 0 || count > int.MaxValue)
            return [];
        var buffer = new float[count];
        fixed (float* pointer = buffer)
            count = NativeMethods.AuroraTableFrames(address, pointer, buffer.LongLength);
        return count == buffer.LongLength ? buffer : [];
    }

    public void Dispose() => _handle.Dispose();

    internal static unsafe AuroraWavetableInfo ToInfo(in NotaAuroraTableInfoRaw raw)
    {
        string hash;
        string name;
        fixed (byte* hashPtr = raw.Hash)
            hash = Convert.ToHexString(new ReadOnlySpan<byte>(hashPtr, 16)).ToLowerInvariant();
        fixed (byte* namePtr = raw.Name)
            name = NativeText.ReadFixedUtf8(namePtr, 255);
        return new AuroraWavetableInfo(raw.Frames, raw.Origin, raw.TruncatedLength != 0, raw.TruncatedFrames != 0,
            raw.UseCustom != 0, raw.Missing != 0, raw.Serial, hash, name);
    }
}

public sealed class TrackAurora
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal TrackAurora(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    public bool SetTable(int oscillator, AuroraWavetable table, bool undoable = true)
    {
        ArgumentNullException.ThrowIfNull(table);
        EngineHandle handle = Handle;
        bool addedRef = false;
        var tableHandle = table.Handle;
        tableHandle.DangerousAddRef(ref addedRef);
        try
        {
            return NativeMethods.AuroraSetTable(handle, _track.Id, oscillator, tableHandle.DangerousGetHandle(), undoable ? 1 : 0) != 0;
        }
        finally
        {
            if (addedRef)
                tableHandle.DangerousRelease();
        }
    }

    public bool ClearTable(int oscillator) =>
        NativeMethods.AuroraClearTable(Handle, _track.Id, oscillator) != 0;

    public bool SetSource(int oscillator, bool useCustom, bool undoable = false) =>
        NativeMethods.AuroraSetSource(Handle, _track.Id, oscillator, useCustom ? 1 : 0, undoable ? 1 : 0) != 0;

    public bool SetMissing(int oscillator, string name) =>
        NativeMethods.AuroraSetMissing(Handle, _track.Id, oscillator, name ?? "") != 0;

    public bool TryGetTableInfo(int oscillator, out AuroraWavetableInfo info)
    {
        if (NativeMethods.AuroraTrackTableInfo(Handle, _track.Id, oscillator, out var raw) == 0)
        {
            info = default;
            return false;
        }
        info = AuroraWavetable.ToInfo(raw);
        return true;
    }

    public unsafe float[] ReadTable(int oscillator)
    {
        EngineHandle handle = Handle;
        long count = NativeMethods.AuroraTableRead(handle, _track.Id, oscillator, null, 0);
        if (count <= 0 || count > int.MaxValue)
            return [];
        var buffer = new float[count];
        fixed (float* pointer = buffer)
            count = NativeMethods.AuroraTableRead(handle, _track.Id, oscillator, pointer, buffer.LongLength);
        return count == buffer.LongLength ? buffer : [];
    }

    public unsafe float[] ReadTablePreview(int oscillator, int repFrames, int gridFrames, int points)
    {
        EngineHandle handle = Handle;
        int count = NativeMethods.AuroraTablePreview(handle, _track.Id, oscillator, repFrames, gridFrames, points, null, 0);
        if (count <= 0)
            return [];
        var buffer = new float[count];
        fixed (float* pointer = buffer)
            count = NativeMethods.AuroraTablePreview(handle, _track.Id, oscillator, repFrames, gridFrames, points, pointer, buffer.Length);
        return count == buffer.Length ? buffer : [];
    }

    public unsafe byte[] GetState(bool includeTables)
    {
        EngineHandle handle = Handle;
        int count = NativeMethods.AuroraState(handle, _track.Id, includeTables ? 1 : 0, null, 0);
        if (count <= 0)
            return [];
        var buffer = new byte[count];
        fixed (byte* pointer = buffer)
            count = NativeMethods.AuroraState(handle, _track.Id, includeTables ? 1 : 0, pointer, buffer.Length);
        return count == buffer.Length ? buffer : [];
    }
}

public readonly record struct AuroraWavetableInfo(int Frames, int Origin, bool TruncatedLength, bool TruncatedFrames,
    bool UseCustom, bool Missing, uint Serial, string Hash, string Name);

internal sealed class AuroraTableHandle : SafeHandle
{
    internal AuroraTableHandle(IntPtr value) : base(IntPtr.Zero, ownsHandle: true) => SetHandle(value);
    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        NativeMethods.AuroraTableFree(handle);
        return true;
    }
}
