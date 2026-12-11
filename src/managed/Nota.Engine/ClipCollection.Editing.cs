// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class ClipCollection
{
    public bool TryGetSnapshot(int index, out ClipSnapshot snapshot)
    {
        _track.EnsureAvailable();
        return ReadSnapshot(_engine, _track.Id, index, out snapshot);
    }

    public void Move(int index, double startBeat)
    {
        _track.EnsureAvailable();
        EngineException.Check(Move(_engine, _track.Id, index, startBeat), nameof(Move));
    }

    public void MoveTo(int index, Track destination, double startBeat)
    {
        _track.EnsureAvailable();
        destination.EnsureOwnedBy(_engine);
        EngineException.Check(MoveTo(_engine, _track.Id, index, destination.Id, startBeat), nameof(MoveTo));
    }

    public void Trim(int index, double startBeat, double lengthBeats)
    {
        _track.EnsureAvailable();
        EngineException.Check(Trim(_engine, _track.Id, index, startBeat, lengthBeats), nameof(Trim));
    }

    public bool TryStretchMidi(int index, double startBeat, double lengthBeats)
    {
        _track.EnsureAvailable();
        return StretchMidi(_engine, _track.Id, index, startBeat, lengthBeats) == EngineResult.Ok;
    }

    /// <summary>Split at an absolute beat and return the second clip's position, or -1 on rejection.</summary>
    public int Split(int index, double beat)
    {
        _track.EnsureAvailable();
        return Split(_engine, _track.Id, index, beat);
    }

    /// <summary>Duplicate the clip and return its new position, or -1 on rejection.</summary>
    public int Duplicate(int index)
    {
        _track.EnsureAvailable();
        return Duplicate(_engine, _track.Id, index);
    }

    public bool Remove(int index)
    {
        _track.EnsureAvailable();
        return Remove(_engine, _track.Id, index) == EngineResult.Ok;
    }

    public void Delete(int index)
    {
        _track.EnsureAvailable();
        EngineException.Check(Remove(_engine, _track.Id, index), nameof(Delete));
    }

    public void SetActive(int index, bool active)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteActive(_engine, _track.Id, index, active), nameof(SetActive));
    }

    public string GetName(int index)
    {
        _track.EnsureAvailable();
        return NativeText.ReadUtf8((b, c) => NativeMethods.ClipGetName(_engine.Handle, _track.Id, index, b, c));
    }

    public void SetName(int index, string name)
    {
        _track.EnsureAvailable();
        NativeMethods.ClipSetName(_engine.Handle, _track.Id, index, name ?? "");
    }

    public ulong GetSourceId(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipSourceId(_engine.Handle, _track.Id, index);
    }

    public bool RestoreSourceId(int index, ulong sourceId)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipRestoreSourceId(_engine.Handle, _track.Id, index, sourceId) == EngineResult.Ok;
    }

    public (double Begin, double End, double Offset)? GetArrangementLoop(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipGetArrangementLoop(_engine.Handle, _track.Id, index,
            out double begin, out double end, out double offset) != 0 ? (begin, end, offset) : null;
    }

    public bool SetArrangementLoop(int index, double begin, double end, double offset, double duration, bool checkpoint)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipSetArrangementLoop(_engine.Handle, _track.Id, index,
            begin, end, offset, duration, checkpoint ? 1 : 0) == EngineResult.Ok;
    }

    public bool ClearArrangementLoop(int index, bool checkpoint)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipClearArrangementLoop(_engine.Handle, _track.Id, index, checkpoint ? 1 : 0) == EngineResult.Ok;
    }

    public (double Offset, double Duration, int Fades)? GetAudioLoopTiming(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipAudioLoopTiming(_engine.Handle, _track.Id, index,
            out double offset, out double duration, out int fades) != 0 ? (offset, duration, fades) : null;
    }

    public bool RestoreAudioLoopTiming(int index, double offset, double duration, int fades)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipRestoreAudioLoopTiming(_engine.Handle, _track.Id, index, offset, duration, fades) == EngineResult.Ok;
    }

    public int MakeLoopOccurrenceUnique(int index, double beat)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipMakeLoopOccurrenceUnique(_engine.Handle, _track.Id, index, beat);
    }

    public bool MakeUnique(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipMakeUnique(_engine.Handle, _track.Id, index) == EngineResult.Ok;
    }

    public bool Copy(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipCopy(_engine.Handle, _track.Id, index) == EngineResult.Ok;
    }

    public bool Cut(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipCut(_engine.Handle, _track.Id, index) == EngineResult.Ok;
    }

    public int Paste(double atBeat)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipPaste(_engine.Handle, _track.Id, atBeat);
    }

    internal static bool ReadSnapshot(Engine engine, int trackId, int index, out ClipSnapshot snapshot)
    {
        bool available = NativeMethods.GetClipInfo(engine.Handle, trackId, index, out var info) != 0;
        snapshot = new ClipSnapshot(info.StartBeat, info.LengthBeats, (ClipKind)info.Kind, info.Active != 0);
        return available;
    }

    private static EngineResult Move(Engine engine, int trackId, int index, double beat) => NativeMethods.ClipMove(engine.Handle, trackId, index, beat);
    private static EngineResult MoveTo(Engine engine, int trackId, int index, int destinationId, double beat) =>
        NativeMethods.ClipMoveToTrack(engine.Handle, trackId, index, destinationId, beat);
    private static EngineResult Trim(Engine engine, int trackId, int index, double beat, double length) =>
        NativeMethods.ClipTrim(engine.Handle, trackId, index, beat, length);
    private static EngineResult StretchMidi(Engine engine, int trackId, int index, double beat, double length) =>
        NativeMethods.ClipStretchMidi(engine.Handle, trackId, index, beat, length);
    private static int Split(Engine engine, int trackId, int index, double beat) => NativeMethods.ClipSplit(engine.Handle, trackId, index, beat);
    private static int Duplicate(Engine engine, int trackId, int index) => NativeMethods.ClipDuplicate(engine.Handle, trackId, index);
    private static EngineResult Remove(Engine engine, int trackId, int index) => NativeMethods.ClipDelete(engine.Handle, trackId, index);
    private static EngineResult WriteActive(Engine engine, int trackId, int index, bool active) =>
        NativeMethods.ClipSetActive(engine.Handle, trackId, index, active ? 1 : 0);
}

public enum ClipKind { Audio = 0, Midi = 1 }
public readonly record struct ClipSnapshot(double StartBeat, double LengthBeats, ClipKind Kind, bool IsActive);
