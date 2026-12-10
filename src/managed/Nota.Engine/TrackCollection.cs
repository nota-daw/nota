// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>The tracks in the active project, in engine order.</summary>
public sealed class TrackCollection
{
    private readonly Engine _engine;

    internal TrackCollection(Engine engine) => _engine = engine;

    public int Count => NativeMethods.TrackCount(_engine.Handle);

    public Track AddAudio() => NewTrack(AddAudioId());

    /// <summary>Add a track with the engine's default synthesizer.</summary>
    public Track AddInstrument() => NewTrack(AddInstrumentId());

    public Track? At(int index) => TryGetInfo(index, out var info) ? NewTrack(info.Id) : null;

    internal int AddAudioId() => NativeMethods.AddAudioTrack(_engine.Handle);
    internal int AddInstrumentId() => NativeMethods.AddInstrumentTrack(_engine.Handle);

    internal bool TryGetInfo(int index, out NativeTrackInfo info) =>
        NativeMethods.GetTrackInfo(_engine.Handle, index, out info) != 0;

    internal bool Contains(int id)
    {
        int count = Count;
        for (int index = 0; index < count; index++)
        {
            if (TryGetInfo(index, out var info) && info.Id == id)
                return true;
        }
        return false;
    }

    private Track NewTrack(int id)
    {
        if (id <= 0)
            throw new InvalidOperationException("The engine could not add a track.");
        return new Track(_engine, id);
    }
}

/// <summary>A track identity within one project. Its clip positions are resolved at call time.</summary>
public sealed class Track
{
    private readonly Engine _engine;
    private readonly long _generation;

    internal Track(Engine engine, int id)
    {
        _engine = engine;
        _generation = engine.ProjectGeneration;
        Id = id;
        Clips = new ClipCollection(engine, this);
    }

    public int Id { get; }
    public ClipCollection Clips { get; }

    public bool IsAvailable => !_engine.IsDisposed && _engine.ProjectGeneration == _generation && _engine.Tracks.Contains(Id);

    /// <summary>Set the track pan, from -1 (left) to 1 (right).</summary>
    public void SetPan(float pan)
    {
        EnsureAvailable();
        EngineException.Check(SetPan(_engine, Id, pan), nameof(SetPan));
    }

    internal static EngineResult SetPan(Engine engine, int id, float pan) =>
        NativeMethods.SetTrackPan(engine.Handle, id, pan);

    internal void EnsureAvailable()
    {
        ObjectDisposedException.ThrowIf(_engine.IsDisposed, _engine);
        if (!IsAvailable)
            throw new InvalidOperationException("The track is no longer available in this project.");
    }
}
