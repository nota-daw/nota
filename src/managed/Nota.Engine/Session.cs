// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Session scenes and slots. Read and edit them on the serialized control thread.
/// A scene number addresses its current position.</summary>
public sealed partial class Session
{
    private readonly Engine _engine;

    internal Session(Engine engine) => _engine = engine;

    public int SceneCount => NativeMethods.SessionSceneCount(_engine.Handle);
    public double LaunchQuantizationBeats => NativeMethods.SessionGetLaunchQuant(_engine.Handle);

    /// <summary>Append a scene and return its index.</summary>
    public int AddScene() => NativeMethods.SessionAddScene(_engine.Handle);

    /// <summary>Remove a scene. Returns false if the index is invalid or this is the last scene.</summary>
    public bool RemoveScene(int scene) => NativeMethods.SessionRemoveScene(_engine.Handle, scene) == EngineResult.Ok;

    public void SetLaunchQuantization(double beats) => EngineException.Check(
        NativeMethods.SessionSetLaunchQuant(_engine.Handle, beats), nameof(SetLaunchQuantization));

    public SlotState GetSlotState(Track track, int scene) =>
        (SlotState)NativeMethods.SessionSlotState(HandleFor(track), track.Id, scene);

    public double GetSlotLength(Track track, int scene) =>
        NativeMethods.SessionSlotLength(HandleFor(track), track.Id, scene);

    public void AddMidiClip(Track track, int scene, double lengthBeats = 4) => EngineException.Check(
        NativeMethods.SessionAddMidiClip(HandleFor(track), track.Id, scene, lengthBeats), nameof(AddMidiClip));

    public int AddAudioFile(Track track, int scene, string path) =>
        NativeMethods.SessionAddAudioFile(HandleFor(track), track.Id, scene, path);

    public unsafe void SetNotes(Track track, int scene, ReadOnlySpan<MidiNote> notes)
    {
        var handle = HandleFor(track);
        Span<NativeMidiNote> native = notes.Length <= 64
            ? stackalloc NativeMidiNote[notes.Length] : new NativeMidiNote[notes.Length];
        for (int i = 0; i < native.Length; i++) native[i] = notes[i].ToNative();
        fixed (NativeMidiNote* pointer = native)
            EngineException.Check(NativeMethods.SessionSetNotes(handle, track.Id, scene, pointer, native.Length), nameof(SetNotes));
    }

    public unsafe MidiNote[] GetNotes(Track track, int scene)
    {
        var handle = HandleFor(track);
        int count = NativeMethods.SessionNoteCount(handle, track.Id, scene);
        if (count <= 0) return [];

        Span<NativeMidiNote> native = count <= 64 ? stackalloc NativeMidiNote[count] : new NativeMidiNote[count];
        int written;
        fixed (NativeMidiNote* pointer = native)
            written = Math.Clamp(NativeMethods.SessionGetNotes(handle, track.Id, scene, pointer, native.Length), 0, native.Length);
        var notes = new MidiNote[written];
        for (int i = 0; i < written; i++) notes[i] = MidiNote.FromNative(native[i]);
        return notes;
    }

    public void LaunchSlot(Track track, int scene) => EngineException.Check(
        NativeMethods.SessionLaunchSlot(HandleFor(track), track.Id, scene), nameof(LaunchSlot));

    public void StopSlot(Track track) => EngineException.Check(
        NativeMethods.SessionStopSlot(HandleFor(track), track.Id), nameof(StopSlot));

    public void LaunchScene(int scene) => EngineException.Check(
        NativeMethods.SessionLaunchScene(_engine.Handle, scene), nameof(LaunchScene));

    public void StopScene(int scene) => EngineException.Check(
        NativeMethods.SessionStopScene(_engine.Handle, scene), nameof(StopScene));

    public void ClearSlot(Track track, int scene) =>
        EngineException.Check(ClearSlotCore(track, scene), nameof(ClearSlot));

    /// <summary>Empty a slot and stop it if it plays. Returns false if it was empty or the edit was rejected.</summary>
    public bool TryClearSlot(Track track, int scene) => ClearSlotCore(track, scene) == EngineResult.Ok;

    private EngineResult ClearSlotCore(Track track, int scene) =>
        NativeMethods.SessionClearSlot(HandleFor(track), track.Id, scene);

    /// <summary>Stop Session clips and hand all tracks back to the Arrangement timeline.</summary>
    public void ReturnToArrangement() => EngineException.Check(
        NativeMethods.SessionBackToArrangement(_engine.Handle), nameof(ReturnToArrangement));

    public int[] GetControllers(Track track, int scene)
    {
        var handle = HandleFor(track);
        int count = NativeMethods.SessionCtlList(handle, track.Id, scene, null, 0);
        if (count <= 0)
            return [];
        var buffer = new int[count];
        int written = NativeMethods.SessionCtlList(handle, track.Id, scene, buffer, count);
        return written == count ? buffer : buffer[..Math.Max(0, written)];
    }

    public unsafe AutomationPoint[] GetController(Track track, int scene, int controller)
    {
        var handle = HandleFor(track);
        return ClipCollection.ReadPoints((ptr, cap) => NativeMethods.SessionCtlGet(handle, track.Id, scene, controller, ptr, cap));
    }

    public unsafe void SetController(Track track, int scene, int controller, ReadOnlySpan<AutomationPoint> points)
    {
        var handle = HandleFor(track);
        EngineException.Check(ClipCollection.WithNativePoints(points,
            (ptr, count) => NativeMethods.SessionCtlSet(handle, track.Id, scene, controller, ptr, count)), nameof(SetController));
    }

    private EngineHandle HandleFor(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        return _engine.Handle;
    }
}

public enum SlotState { Empty = 0, Filled = 1, Queued = 2, Playing = 3, Recording = 4, RecordPending = 5 }
