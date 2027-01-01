// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class TrackCollection
{
    public int ReturnCount => NativeMethods.ReturnTrackCount(_engine.Handle);
    public Track AddGroup() => NewTrack(AddGroupId());

    /// <summary>Add a return bus, or return null when all buses are occupied.</summary>
    public Track? AddReturn()
    {
        int id = AddReturnId();
        return id > 0 ? NewTrack(id) : null;
    }

    /// <summary>Raised just before one or more tracks are removed.</summary>
    public event Action? Removing;

    public bool Remove(Track track)
    {
        track.EnsureOwnedBy(_engine);
        Removing?.Invoke();
        return RemoveId(track.Id);
    }

    public void Move(Track track, int index)
    {
        track.EnsureOwnedBy(_engine);
        EngineException.Check(MoveId(track.Id, index), nameof(Move));
    }

    public Track? Duplicate(Track track)
    {
        track.EnsureOwnedBy(_engine);
        int id = DuplicateId(track.Id);
        return id > 0 ? NewTrack(id) : null;
    }

    /// <summary>Create an empty track with the source track's instrument, devices, and mixer settings.</summary>
    public Track? AddLike(Track source)
    {
        source.EnsureOwnedBy(_engine);
        int id = AddLikeId(source.Id);
        return id > 0 ? NewTrack(id) : null;
    }

    public void SetGroup(Track track, Track? group)
    {
        track.EnsureOwnedBy(_engine);
        group?.EnsureOwnedBy(_engine);
        EngineException.Check(SetGroupId(track.Id, group?.Id ?? -1), nameof(SetGroup));
    }

    public void Ungroup(Track group)
    {
        group.EnsureOwnedBy(_engine);
        EngineException.Check(UngroupId(group.Id), nameof(Ungroup));
    }

    private int AddGroupId() => NativeMethods.AddGroupTrack(_engine.Handle);
    private int AddReturnId() => NativeMethods.AddReturnTrack(_engine.Handle);
    private int DuplicateId(int trackId) => NativeMethods.DuplicateTrack(_engine.Handle, trackId);
    private int AddLikeId(int trackId) => NativeMethods.AddTrackLike(_engine.Handle, trackId);
    private bool RemoveId(int trackId) => NativeMethods.RemoveTrack(_engine.Handle, trackId) == EngineResult.Ok;
    private EngineResult MoveId(int trackId, int index) => NativeMethods.MoveTrack(_engine.Handle, trackId, index);
    private EngineResult UngroupId(int groupId) => NativeMethods.Ungroup(_engine.Handle, groupId);
    private EngineResult SetGroupId(int trackId, int groupId) => NativeMethods.SetTrackGroup(_engine.Handle, trackId, groupId);
    /// <summary>The id the next automation lane takes. Saved with the project so an id is never
    /// used twice; setting it never goes below an id in use.</summary>
    public int NextAutomationLaneId
    {
        get => NativeMethods.NextAutomationLaneId(_engine.Handle);
        set => NativeMethods.SetNextAutomationLaneId(_engine.Handle, value);
    }

    /// <summary>Get a track's return bus index, or -1 if the track is not a return.</summary>
    public int GetReturnIndex(int trackId) => NativeMethods.TrackReturnIndex(_engine.Handle, trackId);

    /// <summary>Group the given current track IDs and return the new group, or null if rejected.</summary>
    public Track? Group(int[] trackIds)
    {
        int id = GroupIds(trackIds);
        return id > 0 ? NewTrack(id) : null;
    }

    /// <summary>Duplicate the selected current track IDs as one edit. Results are in engine order.</summary>
    public IReadOnlyList<Track> Duplicate(int[] trackIds)
    {
        int[] ids = DuplicateIds(trackIds);
        return Array.ConvertAll(ids, NewTrack);
    }

    /// <summary>Remove the selected current track IDs as one edit.</summary>
    public bool Remove(int[] trackIds)
    {
        if (trackIds is not { Length: > 0 }) return false;
        Removing?.Invoke();
        return RemoveIds(trackIds);
    }

    /// <summary>Activates or deactivates tracks in one undo step (specs/153); a group takes everything in
    /// it along. Returns false, changing nothing, for a return or an unknown track, and when turning
    /// tracks off while recording or freezing. Their plug-ins report the new state at once.</summary>
    public bool SetActive(int[] trackIds, bool active) => trackIds is { Length: > 0 }
        && NativeMethods.SetTracksActive(_engine.Handle, trackIds, trackIds.Length, active ? 1 : 0) == EngineResult.Ok
        && _engine.ServicePluginLoads() >= 0;

    private int GroupIds(int[] trackIds) => trackIds is { Length: > 0 }
        ? NativeMethods.CreateGroup(_engine.Handle, trackIds, trackIds.Length) : -1;

    private int[] DuplicateIds(int[] trackIds)
    {
        if (trackIds is not { Length: > 0 }) return [];
        var ids = new int[Count + 1];
        int count = NativeMethods.DuplicateTracks(_engine.Handle, trackIds, trackIds.Length, ids, ids.Length);
        if (count <= 0) return [];
        return count >= ids.Length ? ids : ids[..count];
    }

    private bool RemoveIds(int[] trackIds) => trackIds is { Length: > 0 }
        && NativeMethods.RemoveTracks(_engine.Handle, trackIds, trackIds.Length) == EngineResult.Ok;

    public bool TryMove(Track track, int index)
    {
        track.EnsureOwnedBy(_engine);
        return MoveId(track.Id, index) == EngineResult.Ok;
    }

    public bool TrySetGroup(Track track, Track? group)
    {
        track.EnsureOwnedBy(_engine);
        group?.EnsureOwnedBy(_engine);
        return SetGroupId(track.Id, group?.Id ?? -1) == EngineResult.Ok;
    }

    public bool TryUngroup(Track group)
    {
        group.EnsureOwnedBy(_engine);
        return UngroupId(group.Id) == EngineResult.Ok;
    }

    public Track AddInstrument(InstrumentKind kind)
    {
        EngineHandle handle = _engine.Handle;
        int id = kind switch
        {
            InstrumentKind.Synth => NativeMethods.AddInstrumentTrack(handle),
            InstrumentKind.Sampler => NativeMethods.AddSamplerInstrumentTrack(handle),
            InstrumentKind.PhysicalSynth => NativeMethods.AddPhysicalSynthTrack(handle),
            InstrumentKind.InstrumentRack => NativeMethods.AddInstrumentRackTrack(handle),
            InstrumentKind.DrumRack => NativeMethods.AddDrumRackTrack(handle),
            InstrumentKind.WavetableSynth => NativeMethods.AddWavetableSynthTrack(handle),
            InstrumentKind.VoltSynth => NativeMethods.AddVoltSynthTrack(handle),
            InstrumentKind.BassSynth => NativeMethods.AddBassSynthTrack(handle),
            InstrumentKind.PendulumSynth => NativeMethods.AddPendulumSynthTrack(handle),
            InstrumentKind.OperatorSynth => NativeMethods.AddOperatorSynthTrack(handle),
            InstrumentKind.GrainSynth => NativeMethods.AddGrainSynthTrack(handle),
            InstrumentKind.FluxSynth => NativeMethods.AddFluxSynthTrack(handle),
            InstrumentKind.RhythmMachine => NativeMethods.AddRhythmTrack(handle),
            InstrumentKind.Monolith => NativeMethods.AddMonolithTrack(handle),
            InstrumentKind.Pentad => NativeMethods.AddPentadTrack(handle),
            InstrumentKind.Consort => NativeMethods.AddConsortTrack(handle),
            InstrumentKind.Keys => NativeMethods.AddKeysTrack(handle),
            InstrumentKind.Mosaic => NativeMethods.AddMosaicTrack(handle),
            InstrumentKind.Twin => NativeMethods.AddTwinTrack(handle),
            InstrumentKind.ExternalMidi => NativeMethods.AddExternalMidiTrack(handle),
            InstrumentKind.Custom => NativeMethods.AddCustomInstrumentTrack(handle),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return NewTrack(id);
    }

    public Track AddSampler(string path, int rootNote = 60, bool loop = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        int id = NativeMethods.AddSamplerTrack(_engine.Handle, path, rootNote, loop ? 1 : 0);
        if (id <= 0)
            throw new InvalidOperationException($"Failed to load sampler from '{path}'.");
        return GetOrCreate(id);
    }

    /// <summary>A track with a plug-in instrument that isn't installed here: it is silent, keeps the state
    /// it is given, and its Try again looks for it anew (#1572).</summary>
    public Track AddMissingPluginInstrument(string pluginId)
    {
        ArgumentException.ThrowIfNullOrEmpty(pluginId);
        int id = NativeMethods.AddMissingPluginInstrumentTrack(_engine.Handle, pluginId, "");
        if (id <= 0)
            throw new InvalidOperationException("Failed to keep the missing plugin instrument.");
        return GetOrCreate(id);
    }

    public Track AddPluginInstrument(int catalogIndex)
    {
        int id = NativeMethods.AddPluginInstrumentTrack(_engine.Handle, catalogIndex);
        if (id <= 0)
            throw new InvalidOperationException("Failed to load plugin instrument.");
        return GetOrCreate(id);
    }

    public bool HasClipboard => NativeMethods.TrackHasClipboard(_engine.Handle) != 0;

    public bool Copy(Track track)
    {
        track.EnsureOwnedBy(_engine);
        return NativeMethods.TrackCopy(_engine.Handle, track.Id) == EngineResult.Ok;
    }

    public Track? Paste()
    {
        int id = NativeMethods.TrackPaste(_engine.Handle);
        return id > 0 ? GetOrCreate(id) : null;
    }

    public bool Copy(int[] trackIds) =>
        trackIds is { Length: > 0 } && NativeMethods.TrackCopyMany(_engine.Handle, trackIds, trackIds.Length) == EngineResult.Ok;

    public int[] PasteAfter(int afterTrackId)
    {
        EngineHandle handle = _engine.Handle;
        var buffer = new int[4096];
        int count = NativeMethods.TrackPasteAfter(handle, afterTrackId, buffer, buffer.Length);
        return count > 0 ? buffer[..Math.Min(count, buffer.Length)] : [];
    }
}

public enum InstrumentKind
{
    Synth = 0,
    Sampler = 1,
    PhysicalSynth = 2,
    InstrumentRack = 3,
    DrumRack = 4,
    WavetableSynth = 5,
    VoltSynth = 6,
    BassSynth = 7,
    PendulumSynth = 8,
    OperatorSynth = 9,
    GrainSynth = 10,
    FluxSynth = 11,
    RhythmMachine = 12,
    Monolith = 13,
    Pentad = 14,
    Consort = 15,
    Keys = 16,
    Mosaic = 17,
    Twin = 18,
    ExternalMidi = 19,
    Custom = 20,
}
