// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Track
{
    public bool SetSamplerSample(string path, int rootNote = 60)
    {
        EnsureAvailable();
        return NativeMethods.SetTrackSamplerSample(_engine.Handle, Id, path, rootNote) != 0;
    }

    public bool SetSamplerRoot(int rootNote)
    {
        EnsureAvailable();
        return NativeMethods.SetTrackSamplerRoot(_engine.Handle, Id, rootNote) != 0;
    }

    public float SamplerPlayPosition
    {
        get { EnsureAvailable(); return NativeMethods.SamplerPlayPosition(_engine.Handle, Id); }
    }

    public bool TryGetSamplerInfo(out SamplerInfo info)
    {
        EnsureAvailable();
        bool ok = NativeMethods.TrackSamplerInfo(_engine.Handle, Id, out var native) != 0;
        info = ToSamplerInfo(ok, native);
        return ok;
    }

    public bool SetGrainSample(string path, int rootNote = 60)
    {
        EnsureAvailable();
        return NativeMethods.SetTrackGrainSample(_engine.Handle, Id, path, rootNote) != 0;
    }

    public bool SetGrainRoot(int rootNote)
    {
        EnsureAvailable();
        return NativeMethods.SetTrackGrainRoot(_engine.Handle, Id, rootNote) != 0;
    }

    public bool TryGetGrainInfo(out SamplerInfo info)
    {
        EnsureAvailable();
        bool ok = NativeMethods.TrackGrainInfo(_engine.Handle, Id, out var native) != 0;
        info = ToSamplerInfo(ok, native);
        return ok;
    }

    public int ReadGrainPlayPositions(float[] output)
    {
        ArgumentNullException.ThrowIfNull(output);
        EnsureAvailable();
        return NativeMethods.TrackGrainPlayPositions(_engine.Handle, Id, output, output.Length);
    }

    /// <summary>Set Mosaic's program and start background sample loading. Pass true for <paramref name="undoable"/>
    /// for one undo step (stopping sounding notes); returns false if the track is not Mosaic.</summary>
    public bool SetMosaicProgram(string text, bool undoable = true)
    {
        EnsureAvailable();
        return NativeMethods.MosaicSetProgram(_engine.Handle, Id, text ?? "", undoable ? 1 : 0) != 0;
    }

    public unsafe string GetMosaicProgram()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.MosaicProgram(handle, Id, null, 0);
        if (count <= 0)
            return "";
        var buffer = new byte[count];
        fixed (byte* pointer = buffer)
            count = Math.Min(count, NativeMethods.MosaicProgram(handle, Id, pointer, buffer.Length));
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    public bool TryGetMosaicStatus(out MosaicStatusInfo status)
    {
        EnsureAvailable();
        bool ok = NativeMethods.MosaicStatus(_engine.Handle, Id, out var native) != 0;
        status = ToMosaicStatus(ok, native);
        return ok;
    }

    public long GetMosaicZoneSampleId(int zone)
    {
        EnsureAvailable();
        return NativeMethods.MosaicZoneSampleId(_engine.Handle, Id, zone);
    }

    public void SendInstrumentAction(int id, int intArg, float floatArg)
    {
        EnsureAvailable();
        NativeMethods.InstrumentAction(_engine.Handle, Id, id, intArg, floatArg);
    }

    public bool SetInstrumentStateUndoable(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureAvailable();
        return NativeMethods.InstrumentSetStateUndoable(_engine.Handle, Id, data, data.Length) != 0;
    }

    public int ActiveVoiceCount
    {
        get { EnsureAvailable(); return NativeMethods.TrackActiveVoices(_engine.Handle, Id); }
    }

    public int ReadHeldNotes(int[] output)
    {
        ArgumentNullException.ThrowIfNull(output);
        EnsureAvailable();
        return NativeMethods.TrackHeldNotes(_engine.Handle, Id, output, output.Length);
    }

    /// <summary>The pitches the instrument is held on, whatever holds them (clips, Session, live
    /// input, MIDI from other tracks), after the MIDI effects: a bit per pitch, 0–63 in
    /// <paramref name="low"/> and 64–127 in <paramref name="high"/>. For drawing. Returns how many.</summary>
    public unsafe int ReadSoundingNotes(out ulong low, out ulong high)
    {
        EnsureAvailable();
        ulong* bits = stackalloc ulong[2];
        int count = NativeMethods.TrackSoundingNotes(_engine.Handle, Id, bits);
        low = bits[0];
        high = bits[1];
        return count;
    }

    public int ReadInstrumentScope(float[] output)
    {
        ArgumentNullException.ThrowIfNull(output);
        EnsureAvailable();
        return NativeMethods.TrackInstrumentScope(_engine.Handle, Id, output, output.Length);
    }

    public int ReadInstrumentOutput(float[] output)
    {
        ArgumentNullException.ThrowIfNull(output);
        EnsureAvailable();
        return NativeMethods.TrackInstrumentOutput(_engine.Handle, Id, output, output.Length);
    }

    public bool SetExternalMidi(string outputUid, int channel, string outputName = "", string roleId = "")
    {
        EnsureAvailable();
        return NativeMethods.ExternalMidiSet(_engine.Handle, Id, outputUid ?? "", outputName ?? "", roleId ?? "", channel) == EngineResult.Ok;
    }

    public ExternalMidiInfo? GetExternalMidi()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int channel = NativeMethods.ExternalMidiChannel(handle, Id);
        if (channel < 0)
            return null;
        string ReadField(int field)
        {
            int count = NativeMethods.ExternalMidiText(handle, Id, field, null, 0);
            if (count <= 0)
                return "";
            var buffer = new byte[count + 1];
            NativeMethods.ExternalMidiText(handle, Id, field, buffer, buffer.Length);
            return Encoding.UTF8.GetString(buffer, 0, count);
        }
        return new ExternalMidiInfo(ReadField(0), channel, ReadField(1), ReadField(2));
    }

    public int ExternalMidiStatus
    {
        get { EnsureAvailable(); return NativeMethods.ExternalMidiStatus(_engine.Handle, Id); }
    }

    public uint ExternalMidiDropped
    {
        get { EnsureAvailable(); return NativeMethods.ExternalMidiDropped(_engine.Handle, Id); }
    }

    internal static SamplerInfo ToSamplerInfo(bool ok, in NativeSamplerInfo native) =>
        ok ? new SamplerInfo(native.SampleId, native.RootNote, native.Loop != 0) : default;

    internal static MosaicStatusInfo ToMosaicStatus(bool ok, in NativeMosaicStatus native) =>
        ok ? new MosaicStatusInfo(native.State, native.FilesDone, native.FilesTotal, native.Missing,
            native.Zones, native.Serial, native.DiskDone, native.DiskTotal, native.RamBytes) : default;
}

public readonly record struct SamplerInfo(long SampleId, int RootNote, bool Loop);
public readonly record struct MosaicStatusInfo(int State, int FilesDone, int FilesTotal, int Missing,
    int Zones, int Serial, long DiskDone, long DiskTotal, long RamBytes);
public readonly record struct ExternalMidiInfo(string OutputUid, int Channel, string OutputName, string RoleId)
{
    public const int KeepChannels = 0;
    public const int Kind = 19;
}
