// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>The tracks in the active project, in engine order.</summary>
public sealed partial class TrackCollection
{
    private readonly Engine _engine;
    private readonly Dictionary<int, Track> _cache = new();
    private long _cacheGeneration = -1;

    internal TrackCollection(Engine engine) => _engine = engine;

    public int Count => NativeMethods.TrackCount(_engine.Handle);

    public Track Master => _engine.MasterTrack;

    public Track AddAudio() => NewTrack(AddAudioId());

    /// <summary>Add a track with the engine's default synthesizer.</summary>
    public Track AddInstrument() => NewTrack(AddInstrumentId());

    public Track? At(int index) => TryGetInfo(index, out var info) ? GetOrCreate(info.Id) : null;

    /// <summary>Read a clip snapshot for a track ID without creating a track or clip object.</summary>
    public bool TryGetClipSnapshot(int trackId, int clipIndex, out ClipSnapshot snapshot) =>
        ClipCollection.ReadSnapshot(_engine, trackId, clipIndex, out snapshot);

    public Track? FindById(int id)
    {
        _ = _engine.Handle;
        if (id == Master.Id)
            return _engine.MasterTrack;
        if (!TryGetInfoById(id, out _, out int index))
            return null;
        Track track = GetOrCreate(id);
        track.IndexHint = index;
        return track;
    }

    public bool TryGetSnapshot(int index, out TrackSnapshot snapshot)
    {
        bool available = TryGetInfo(index, out var info);
        snapshot = ToSnapshot(info);
        return available;
    }

    private int AddAudioId() => NativeMethods.AddAudioTrack(_engine.Handle);
    private int AddInstrumentId() => NativeMethods.AddInstrumentTrack(_engine.Handle);

    private bool TryGetInfo(int index, out NativeTrackInfo info) =>
        NativeMethods.GetTrackInfo(_engine.Handle, index, out info) != 0;

    internal bool TryGetInfoById(int id, out NativeTrackInfo info, out int index)
    {
        if (_cacheGeneration == _engine.ProjectGeneration && _cache.TryGetValue(id, out var track))
        {
            index = track.IndexHint;
            if (index >= 0 && TryGetInfo(index, out info) && info.Id == id)
                return true;
        }
        int count = Count;
        for (index = 0; index < count; index++)
        {
            if (TryGetInfo(index, out info) && info.Id == id)
                return true;
        }
        index = -1;
        info = default;
        return false;
    }

    private Track NewTrack(int id)
    {
        if (id <= 0)
            throw new InvalidOperationException("The engine could not add a track.");
        return GetOrCreate(id);
    }

    private Track GetOrCreate(int id)
    {
        long generation = _engine.ProjectGeneration;
        if (_cacheGeneration != generation)
        {
            _cache.Clear();
            _cacheGeneration = generation;
        }
        if (!_cache.TryGetValue(id, out var track))
        {
            track = new Track(_engine, id);
            _cache[id] = track;
        }
        return track;
    }

    private static TrackSnapshot ToSnapshot(in NativeTrackInfo info) =>
        new(info.Id, (TrackKind)info.Kind, info.ClipCount, info.Volume, info.Pan,
            info.Muted != 0, info.Soloed != 0, info.Armed != 0, info.GroupId);
}

/// <summary>A track identity within one project. Its clip positions are resolved at call time.</summary>
public sealed partial class Track
{
    private readonly Engine _engine;
    private readonly long _generation;
    private readonly bool _isMaster;

    internal Track(Engine engine, int id, bool isMaster = false)
    {
        _engine = engine;
        _generation = engine.ProjectGeneration;
        _isMaster = isMaster;
        Id = id;
        Clips = new ClipCollection(engine, this);
        Devices = new DeviceChain(engine, this);
        Automation = new AutomationLanes(engine, this);
        Modulation = new ModulatorCollection(engine, this);
        Aurora = new TrackAurora(engine, this);
        Rhythm = new RhythmMachine(engine, this);
        Rack = new InstrumentRack(engine, this);
    }

    public int Id { get; }
    public bool IsMaster => _isMaster;
    internal int IndexHint { get; set; } = -1;
    public ClipCollection Clips { get; }
    public DeviceChain Devices { get; }
    public AutomationLanes Automation { get; }
    public ModulatorCollection Modulation { get; }
    public TrackAurora Aurora { get; }
    public RhythmMachine Rhythm { get; }
    public InstrumentRack Rack { get; }

    public bool IsAvailable => _isMaster ? !_engine.IsDisposed : TryGetCurrentInfo(out _);

    /// <summary>Reads a detached snapshot of the track's current properties.</summary>
    public bool TryGetSnapshot(out TrackSnapshot snapshot)
    {
        bool available = TryGetCurrentInfo(out var info);
        snapshot = new TrackSnapshot(info.Id, (TrackKind)info.Kind, info.ClipCount, info.Volume, info.Pan,
            info.Muted != 0, info.Soloed != 0, info.Armed != 0, info.GroupId);
        return available;
    }

    private bool TryGetCurrentInfo(out NativeTrackInfo info)
    {
        if (!_isMaster && !_engine.IsDisposed && _engine.ProjectGeneration == _generation)
        {
            bool found = _engine.Tracks.TryGetInfoById(Id, out info, out int index);
            IndexHint = index;
            return found;
        }
        info = default;
        return false;
    }

    /// <summary>Set the track pan, from -1 (left) to 1 (right).</summary>
    public void SetPan(float pan)
    {
        EnsureAvailable();
        EngineException.Check(SetPan(_engine, Id, pan), nameof(SetPan));
    }

    private static EngineResult SetPan(Engine engine, int id, float pan) =>
        NativeMethods.SetTrackPan(engine.Handle, id, pan);

    internal void EnsureAvailable()
    {
        ObjectDisposedException.ThrowIf(_engine.IsDisposed, _engine);
        if (!IsAvailable)
            throw new InvalidOperationException("The track is no longer available in this project.");
    }

    internal void EnsureOwnedBy(Engine engine)
    {
        if (!ReferenceEquals(_engine, engine))
            throw new ArgumentException("The track belongs to another engine.");
        EnsureAvailable();
    }
}

public enum TrackKind { Audio = 0, Instrument = 1, Return = 2, Group = 3 }
public readonly record struct TrackSnapshot(int Id, TrackKind Kind, int ClipCount, float Volume, float Pan,
    bool IsMuted, bool IsSoloed, bool IsArmed, int GroupId);
