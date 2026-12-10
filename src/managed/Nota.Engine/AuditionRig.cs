// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Detached chain for rendering preset previews. The render can be cancelled from another thread.</summary>
public sealed class AuditionRig : IDisposable
{
    private readonly AuditionHandle _handle;

    internal AuditionRig(double sampleRate)
    {
        SampleRate = sampleRate;
        IntPtr address = NativeMethods.AuditionCreate(sampleRate);
        if (address == IntPtr.Zero) throw new InvalidOperationException("The engine could not create an audition rig.");
        _handle = new AuditionHandle(address);
    }

    public double SampleRate { get; }
    public double Seconds => NativeMethods.AuditionSeconds(Handle);
    public AuditionRig CreatePart() => new(SampleRate);

    internal AuditionHandle Handle
    {
        get { ObjectDisposedException.ThrowIf(_handle.IsClosed, this); return _handle; }
    }

    public bool SetInstrument(int kind) => NativeMethods.AuditionSetInstrument(Handle, kind) != 0;
    public bool InstrumentParam(string id, float value) => NativeMethods.AuditionInstrumentParam(Handle, id, value) != 0;
    public int AddDevice(int kind) => NativeMethods.AuditionAddDevice(Handle, kind);
    public bool DeviceParam(int index, string name, float value) => NativeMethods.AuditionDeviceParam(Handle, index, name, value) != 0;
    public int AddMidiEffect(int kind) => NativeMethods.AuditionAddMidiEffect(Handle, kind);
    public bool MidiParam(int index, string name, float value) => NativeMethods.AuditionMidiParam(Handle, index, name, value) != 0;
    public bool SetSamplerSample(string? path, int rootNote = 60) => NativeMethods.AuditionSetSamplerSample(Handle, path, rootNote) != 0;
    /// <summary>Nota Mosaic's program; returns once its samples are loaded.</summary>
    public bool SetMosaicProgram(string text) => NativeMethods.AuditionSetMosaicProgram(Handle, text) != 0;
    public bool InstrumentState(byte[] data) => data.Length > 0 && NativeMethods.AuditionInstrumentState(Handle, data, data.Length) != 0;
    public bool AddSourceFrom(AuditionRig part, float gain)
        => NativeMethods.AuditionAddSourceFrom(Handle, part.Handle, gain) != 0;
    public bool UseCachedSource(string key) => NativeMethods.AuditionUseCachedSource(Handle, key) != 0;
    public bool CacheSource(string key, float targetPeak) => NativeMethods.AuditionCacheSource(Handle, key, targetPeak) != 0;
    public bool UseKit() => NativeMethods.AuditionUseKit(Handle) != 0;
    public int KitAddPad(int note, string path, float gain, float pan, int choke)
        => NativeMethods.AuditionKitAddPad(Handle, note, path, gain, pan, choke);
    public int KitPadAddDevice(int pad, int kind) => NativeMethods.AuditionKitPadAddDevice(Handle, pad, kind);
    public bool KitPadDeviceParam(int pad, int device, string name, float value)
        => NativeMethods.AuditionKitPadDeviceParam(Handle, pad, device, name, value) != 0;
    public bool SetSourceFile(string path, double maxSeconds) => NativeMethods.AuditionSetSourceFile(Handle, path, maxSeconds) != 0;

    /// <summary>Render the phrase and its tail. Returns -1 if cancelled or empty.</summary>
    public unsafe long Render(ReadOnlySpan<AuditionNote> notes, double bpm, double phraseBeats, double maxTailSeconds, bool rolling = false)
    {
        Span<NativeMethods.NotaAuditionNote> native = notes.Length <= 64
            ? stackalloc NativeMethods.NotaAuditionNote[notes.Length] : new NativeMethods.NotaAuditionNote[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            var note = notes[i];
            native[i] = new NativeMethods.NotaAuditionNote
            {
                StartBeat = note.StartBeat,
                LengthBeats = note.LengthBeats,
                Pitch = note.Pitch,
                Velocity = note.Velocity,
            };
        }
        fixed (NativeMethods.NotaAuditionNote* pointer = native)
            return NativeMethods.AuditionRender(Handle, pointer, notes.Length, bpm, phraseBeats, maxTailSeconds, rolling ? 1 : 0);
    }

    public int ReadPeaks(float[] minMax, int maxPoints) =>
        NativeMethods.AuditionPeaks(Handle, minMax, Math.Min(maxPoints, minMax.Length / 2));

    public void Cancel()
    {
        if (_handle.IsClosed) return;
        try { NativeMethods.AuditionCancel(_handle); }
        catch (ObjectDisposedException) when (_handle.IsClosed) { }
    }

    public void Dispose() => _handle.Dispose();
}

public readonly record struct AuditionNote(double StartBeat, double LengthBeats, int Pitch, float Velocity);

internal sealed class AuditionHandle : SafeHandle
{
    internal AuditionHandle(IntPtr value) : base(IntPtr.Zero, ownsHandle: true) => SetHandle(value);
    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        NativeMethods.AuditionDestroy(handle);
        return true;
    }
}
