// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Instrument, MIDI effects, and audio effects on a track.</summary>
public sealed partial class DeviceChain
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal DeviceChain(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    public int AudioEffectCount => NativeMethods.TrackDeviceCount(Handle, _track.Id);
    public int MidiEffectCount => NativeMethods.TrackMidiEffectCount(Handle, _track.Id);
    /// <summary>Identity of the MIDI effect at this position, or zero when absent.</summary>
    public ulong GetMidiEffectIdentity(int index) =>
        NativeMethods.RoutingObjectId(Handle, _track.Id, -1, -1, 2, index);

    public int InstrumentKind => NativeMethods.TrackInstrumentKind(Handle, _track.Id);
    public bool HasInstrument => InstrumentKind != -2;
    public long InstrumentId => NativeMethods.TrackInstrumentId(Handle, _track.Id);
    public InstrumentEdit EditInstrument() => new(_engine, _track);
    public bool InstrumentSupportsMpe => NativeMethods.TrackInstrumentSupportsMpe(Handle, _track.Id) != 0;
    public string InstrumentPluginId => NativeText.PtrToUtf8(NativeMethods.TrackInstrumentPluginId(Handle, _track.Id)) ?? "";
    public int LatencySamples => NativeMethods.TrackLatencySamples(Handle, _track.Id);

    public int DeviceClipboardKind => NativeMethods.DeviceClipboardKind(_engine.Handle);
    public bool DeviceClipboardHasSidechain => NativeMethods.DeviceClipboardSidechain(_engine.Handle) != 0;
    public int DeviceClipboardCount => NativeMethods.DeviceClipboardCount(_engine.Handle);

    public AudioEffect? AudioEffectAt(int index)
    {
        if (index < 0) return null;
        long id = NativeMethods.TrackDeviceId(Handle, _track.Id, index);
        return id > 0 ? new AudioEffect(_engine, _track, id) : null;
    }

    public EffectRack EffectRackAt(int deviceAddress) => new(_engine, _track, deviceAddress);
    public MidiEffectRack MidiRackAt(int midiEffectIndex) => new(_engine, _track, midiEffectIndex);

    public AudioEffect? AddAudioEffect(int kind) =>
        AudioEffectAt(AddAudioEffectIndex(kind));

    public int AddAudioEffectIndex(int kind) =>
        NativeMethods.AddBuiltinDevice(Handle, _track.Id, kind);

    public AudioEffect? AddAudioPlugin(int catalogIndex) =>
        AudioEffectAt(AddAudioPluginIndex(catalogIndex));

    public int AddAudioPluginIndex(int catalogIndex) =>
        NativeMethods.AddTrackEffectPlugin(Handle, _track.Id, catalogIndex);

    /// <summary>Puts in a plug-in that isn't installed here: it passes audio through, keeps the state
    /// it is given, and its Try again looks for it anew (specs/155).</summary>
    public int AddMissingAudioPluginIndex(string pluginId)
    {
        return NativeMethods.AddMissingTrackEffectPlugin(Handle, _track.Id, pluginId, "");   // the engine reads the name from the id
    }

    public void MoveAudioEffect(int fromIndex, int toIndex) => EngineException.Check(
        NativeMethods.MoveDevice(Handle, _track.Id, fromIndex, toIndex), nameof(MoveAudioEffect));

    public bool RemoveAudioEffect(int index) =>
        NativeMethods.RemoveDevice(Handle, _track.Id, index) == EngineResult.Ok;

    public void RemoveAudioEffectOrThrow(int index) => EngineException.Check(
        NativeMethods.RemoveDevice(Handle, _track.Id, index), nameof(RemoveAudioEffect));

    public bool CopyAudioEffect(int index) =>
        NativeMethods.CopyDevice(Handle, _track.Id, index) == EngineResult.Ok;

    public int PasteAudioEffect(int atIndex) =>
        NativeMethods.PasteDevice(Handle, _track.Id, atIndex);

    public int DuplicateAudioEffect(int index) =>
        NativeMethods.DuplicateDevice(Handle, _track.Id, index);

    public void SetInstrument(int kind) => EngineException.Check(
        NativeMethods.SetTrackBuiltinInstrument(Handle, _track.Id, kind), nameof(SetInstrument));

    public bool TrySetBuiltinInstrument(int kind) =>
        NativeMethods.SetTrackBuiltinInstrument(Handle, _track.Id, kind) == EngineResult.Ok;

    public void SetInstrumentPlugin(int catalogIndex) => EngineException.Check(
        NativeMethods.SetTrackInstrumentPlugin(Handle, _track.Id, catalogIndex), nameof(SetInstrumentPlugin));

    /// <summary>Remove the track's instrument, leaving an empty instrument track (#451).</summary>
    public bool ClearInstrument() =>
        NativeMethods.TrackClearInstrument(Handle, _track.Id) == EngineResult.Ok;

    public bool CopyInstrument() =>
        NativeMethods.CopyInstrument(Handle, _track.Id) == 1;

    /// <summary>Paste the clipboard instrument over this track's instrument: 0 succeeded,
    /// -1 empty clipboard, -2 not an instrument track, -3 clone failed.</summary>
    public int PasteInstrument() =>
        NativeMethods.PasteInstrument(Handle, _track.Id);

    public int AddMidiEffect(int kind) => NativeMethods.AddMidiEffect(Handle, _track.Id, kind);
    public void MoveMidiEffect(int fromIndex, int toIndex) =>
        NativeMethods.MoveMidiEffect(Handle, _track.Id, fromIndex, toIndex);
    public bool RemoveMidiEffect(int index) => NativeMethods.RemoveMidiEffect(Handle, _track.Id, index) == EngineResult.Ok;
    public bool CopyMidiEffect(int index) => NativeMethods.CopyMidiEffect(Handle, _track.Id, index) == EngineResult.Ok;
    public int PasteMidiEffect(int atIndex) => NativeMethods.PasteMidiEffect(Handle, _track.Id, atIndex);
    public int DuplicateMidiEffect(int index) => NativeMethods.DuplicateMidiEffect(Handle, _track.Id, index);

    /// <summary>Move or copy a device to another track in one undo step. Returns the destination index,
    /// -1 for an invalid address, -2 if the destination cannot accept it, or -3 if cloning failed.</summary>
    public int TransferDevice(int family, int index, Track destination, int atIndex, bool keepSource, out int flags)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.EnsureOwnedBy(_engine);
        return NativeMethods.TransferDevice(Handle, _track.Id, family, index, destination.Id, atIndex,
            keepSource ? 1 : 0, out flags);
    }

    public int WrapInRack(int deviceIndex) =>
        NativeMethods.WrapDeviceInRack(Handle, _track.Id, deviceIndex);

    public int UnwrapRack(int deviceIndex) =>
        NativeMethods.UnwrapRack(Handle, _track.Id, deviceIndex);

    /// <summary>Group a contiguous run into a rack in one undo step. Returns the rack address, or a negative refusal code.</summary>
    public int GroupDevices(int midiFirst, int midiCount, bool withInstrument, int fxFirst, int fxCount) =>
        withInstrument && PlaysMissingSample ? (int)GroupRefusal.MissingSample
        : NativeMethods.GroupDevices(Handle, _track.Id, midiFirst, midiCount, withInstrument ? 1 : 0, fxFirst, fxCount);

    // A rack saves a Sampler's audio, not the name of its file: the silence that stands in for a missing
    // file would replace the recording for good (#1573).
    private bool PlaysMissingSample =>
        (_track.TryGetSamplerInfo(out var info) || _track.TryGetGrainInfo(out info)) && _engine.Samples.IsMissing(info.SampleId);

    /// <summary>Dissolve a one-chain rack in one undo step. Returns the unwrapped device count, or a negative refusal code.</summary>
    public int UngroupRack(int family, int index, out int dropped) =>
        NativeMethods.UngroupRack(Handle, _track.Id, family, index, out dropped);

    public int CopyDevices(int[] midiIndices, bool withInstrument, int[] fxIndices)
    {
        ArgumentNullException.ThrowIfNull(midiIndices);
        ArgumentNullException.ThrowIfNull(fxIndices);
        return NativeMethods.CopyDevices(Handle, _track.Id, midiIndices, midiIndices.Length,
            withInstrument ? 1 : 0, fxIndices, fxIndices.Length);
    }

    public int PasteDevices(int midiAt, int fxAt, out int skipped) =>
        NativeMethods.PasteDevices(Handle, _track.Id, midiAt, fxAt, out skipped);

    internal static byte[] ReadBlob(Func<byte[]?, int, int> read, bool requireExactSize = false)
    {
        int size = read(null, 0);
        if (size == 0)
            return [];

        // The getter reports the full size even when the buffer is too small.
        // Discard any partial copy and retry once if the state grew.
        for (int attempt = 0; attempt < 2 && size > 0; attempt++)
        {
            var buffer = new byte[size];
            int got = read(buffer, size);
            if (got < 0) break;
            if (got == size) return buffer;
            if (requireExactSize) return [];
            if (got < size) return buffer[..got];
            size = got;
        }
        throw new InvalidOperationException("The plug-in could not save its state.");
    }
}

/// <summary>What a device transfer (specs/043) moves: an audio effect, a MIDI effect or the
/// track's instrument. Matches nota_track_transfer_device's family.</summary>
public enum DeviceFamily { Audio = 0, Midi = 1, Instrument = 2 }

/// <summary>What a device transfer did besides moving the device (nota_track_transfer_device's out_flags).</summary>
[Flags]
public enum TransferFlags { None = 0, SidechainCleared = 1, LinksDropped = 2, SourceTrackRemoved = 4 }

/// <summary>Why nota_track_group_devices refused a run (specs/044).</summary>
public enum GroupRefusal
{
    BadRun = -2, NotContiguous = -3, RackInRun = -4, CantHost = -5, InstrumentCantNest = -6, NotInstrumentTrack = -7,
    /// <summary>The instrument's audio file is missing. Refused here, not by the engine.</summary>
    MissingSample = -8,
}

/// <summary>Why nota_track_ungroup_rack refused (specs/044).</summary>
public enum UngroupRefusal { NotARack = -2, SeveralChains = -3, DrumRack = -4, NoInstrument = -5 }

/// <summary>What an ungroup left behind (nota_track_ungroup_rack's out_dropped).</summary>
[Flags]
public enum UngroupDropped { None = 0, MacroMappings = 1, ChainMix = 2 }
