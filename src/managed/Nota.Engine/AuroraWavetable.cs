// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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

    public static AuroraWavetableResult Build(string path, out AuroraWavetable? table)
    {
        table = null;
        if (string.IsNullOrEmpty(path))
            return AuroraWavetableResult.InvalidArgument;
        var result = (AuroraWavetableResult)NativeMethods.AuroraTableBuild(path, out IntPtr address);
        if (result == AuroraWavetableResult.Ok && address != IntPtr.Zero)
            table = new AuroraWavetable(address);
        return result;
    }

    public static unsafe AuroraWavetableResult FromFrames(float[] frames, int frameCount, string name, int origin, out AuroraWavetable? table)
    {
        table = null;
        if (frames is null || frameCount <= 0 || (long)frameCount * 2048 > frames.LongLength)
            return AuroraWavetableResult.InvalidArgument;
        AuroraWavetableResult result;
        IntPtr address;
        fixed (float* pointer = frames)
            result = (AuroraWavetableResult)NativeMethods.AuroraTableFromFrames(pointer, frameCount, name ?? "", origin, out address);
        if (result == AuroraWavetableResult.Ok && address != IntPtr.Zero)
            table = new AuroraWavetable(address);
        return result;
    }

    public AuroraWavetableInfo GetInfo()
    {
        return NativeMethods.AuroraTableInfo(Handle, out var raw) != 0 ? ToInfo(raw) : default;
    }

    public unsafe float[] ReadFrames()
    {
        AuroraTableHandle handle = Handle;
        long count = NativeMethods.AuroraTableFrames(handle, null, 0);
        if (count <= 0 || count > int.MaxValue)
            return [];
        var buffer = new float[count];
        fixed (float* pointer = buffer)
            count = NativeMethods.AuroraTableFrames(handle, pointer, buffer.LongLength);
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

/// <summary>Reads and edits a track's Aurora tables on the serialized control thread.</summary>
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

    /// <summary>Assigns the table to oscillator 0 or 1 and selects it for playback. The engine
    /// retains its own reference. An undoable edit stops the instrument's sounding notes.
    /// Returns false when the track's instrument or oscillator does not accept a table.</summary>
    public bool SetTable(int oscillator, AuroraWavetable table, bool undoable = true)
    {
        ArgumentNullException.ThrowIfNull(table);
        return NativeMethods.AuroraSetTable(Handle, _track.Id, oscillator, table.Handle, undoable ? 1 : 0) != 0;
    }

    /// <summary>Removes the imported table as one undo step.</summary>
    public bool ClearTable(int oscillator) =>
        NativeMethods.AuroraClearTable(Handle, _track.Id, oscillator) != 0;

    /// <summary>Selects the imported table or the built-in bank. An undoable change republishes
    /// the instrument. Project loads can set the source in place without an undo entry.</summary>
    public bool SetSource(int oscillator, bool useCustom, bool undoable = false) =>
        NativeMethods.AuroraSetSource(Handle, _track.Id, oscillator, useCustom ? 1 : 0, undoable ? 1 : 0) != 0;

    /// <summary>Remembers the name of a table that could not be restored. An empty name clears it.</summary>
    public bool SetMissing(int oscillator, string name) =>
        NativeMethods.AuroraSetMissing(Handle, _track.Id, oscillator, name ?? "") != 0;

    /// <summary>Returns false for an instrument or oscillator without Aurora's table slots.</summary>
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

    /// <summary>Copies the slot's base frames. An empty slot returns an empty array.</summary>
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

    /// <summary>Copies representative frames and then evenly spaced grid frames with
    /// <paramref name="points"/> samples per frame. An empty slot returns an empty array.</summary>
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

    /// <summary>Copies the instrument state. Project bundles can keep table frames in separate files.</summary>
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

/// <summary>Metadata for a custom wavetable or a track's wavetable slot.</summary>
public readonly record struct AuroraWavetableInfo(int Frames, int Origin, bool TruncatedLength, bool TruncatedFrames,
    bool UseCustom, bool Missing, uint Serial, string Hash, string Name)
{
    public bool HasTable => Frames > 0;
}

public enum AuroraWavetableResult
{
    Ok = 0,
    DecodeFailed = -1,
    UnsupportedFormat = -2,
    Silent = -3,
    Empty = -4,
    InvalidArgument = -5,
}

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
