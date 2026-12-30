// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>The tracks in the active project, in engine order. Serialize authoring and
/// track lookups on the control thread.</summary>
public sealed partial class TrackCollection
{
    private readonly Engine _engine;
    private readonly Dictionary<int, Track> _cache = new();
    private long _cacheGeneration = -1;

    internal TrackCollection(Engine engine) => _engine = engine;

    public int Count => NativeMethods.TrackCount(_engine.Handle);

    /// <summary>Service asynchronous plugin loads up to <paramref name="timeoutMilliseconds"/> and return the count still pending.</summary>
    public int WaitForPluginLoads(int timeoutMilliseconds = 0) =>
        NativeMethods.PluginLoadsWait(_engine.Handle, timeoutMilliseconds);

    /// <summary>Audio clips whose ARA plug-in still analyses them (specs/155). An export or a freeze
    /// waits for them.</summary>
    public int PendingAraClips => NativeMethods.AraPending(_engine.Handle);

    /// <summary>Changes when another project replaces the tracks and their sample ids.</summary>
    public long ProjectGeneration => _engine.ProjectGeneration;

    /// <summary>Whether this is a current track of this collection.</summary>
    public bool Contains(Track track) => track.IsOwnedBy(_engine) && track.IsAvailable;

    public Track Master => _engine.MasterTrack;

    public Track AddAudio() => NewTrack(AddAudioId());

    /// <summary>What every track's M and S keys show, in track order (specs/156). Returns the track
    /// count, growing <paramref name="states"/> to hold them all.</summary>
    public int ReadMix(ref TrackMixState[] states)
    {
        int n = NativeMethods.ReadTrackMix(_engine.Handle, states, states.Length);
        if (n <= states.Length) return n;
        states = new TrackMixState[n + 16];
        return NativeMethods.ReadTrackMix(_engine.Handle, states, states.Length);
    }

    /// <summary>Add an instrument track with no instrument loaded yet (#451).</summary>
    public Track AddEmptyInstrument() => NewTrack(NativeMethods.AddEmptyInstrumentTrack(_engine.Handle));

    /// <summary>Add a track with the engine's default synthesizer.</summary>
    public Track AddInstrument() => NewTrack(AddInstrumentId());

    /// <summary>Get the track at its current position, or null if the position is absent.</summary>
    public Track? At(int index)
    {
        if (!TryGetInfo(index, out var info)) return null;
        Track track = GetOrCreate(info.Id);
        track.IndexHint = index;
        return track;
    }

    /// <summary>Read a clip snapshot for a track ID without creating a track or clip object.</summary>
    public bool TryGetClipSnapshot(int trackId, int clipIndex, out ClipSnapshot snapshot) =>
        ClipCollection.ReadSnapshot(_engine, trackId, clipIndex, out snapshot);

    /// <summary>Resolve an ID in the current project, or return null if no track has that ID.</summary>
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
        => TryGetSnapshot(out snapshot, out _);

    /// <summary>Reads the track's snapshot and current position in the track collection.
    /// Returns false with index -1 when the track has no position in the current project.</summary>
    public bool TryGetSnapshot(out TrackSnapshot snapshot, out int index)
    {
        bool available = TryGetCurrentInfo(out var info);
        snapshot = new TrackSnapshot(info.Id, (TrackKind)info.Kind, info.ClipCount, info.Volume, info.Pan,
            info.Muted != 0, info.Soloed != 0, info.Armed != 0, info.GroupId);
        index = available ? IndexHint : -1;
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

    internal bool IsOwnedBy(Engine engine) => ReferenceEquals(_engine, engine);

    internal void EnsureOwnedBy(Engine engine)
    {
        if (!IsOwnedBy(engine))
            throw new ArgumentException("The track belongs to another engine.");
        EnsureAvailable();
    }
}

public enum TrackKind { Audio = 0, Instrument = 1, Return = 2, Group = 3 }
public readonly record struct TrackSnapshot(int Id, TrackKind Kind, int ClipCount, float Volume, float Pan,
    bool IsMuted, bool IsSoloed, bool IsArmed, int GroupId);
