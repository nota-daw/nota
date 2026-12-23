// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Session
{
    private const int AudioClipIndexBase = -2;
    public static int AudioClipIndex(int scene) => AudioClipIndexBase - scene;
    /// <summary>The scene a clip index addresses, or -1 for an arrangement clip.</summary>
    public static int AudioClipScene(int clipIndex) => clipIndex <= AudioClipIndexBase ? AudioClipIndexBase - clipIndex : -1;

    /// <summary>Whether the Arrangement plays alongside Session clips.</summary>
    public bool IsArrangementActive => NativeMethods.ArrangementActive(_engine.Handle) != 0;

    public bool FollowEnabled
    {
        get => NativeMethods.SessionGetFollow(_engine.Handle) != 0;
        set => NativeMethods.SessionSetFollow(_engine.Handle, value ? 1 : 0);
    }

    public double RecordLengthBeats
    {
        get => NativeMethods.SessionGetRecordLength(_engine.Handle);
        set => NativeMethods.SessionSetRecordLength(_engine.Handle, value);
    }

    public void SetSlotLength(Track track, int scene, double lengthBeats) => EngineException.Check(
        NativeMethods.SessionSetSlotLength(HandleFor(track), track.Id, scene, lengthBeats), nameof(SetSlotLength));

    public float GetSlotGain(Track track, int scene) =>
        NativeMethods.SessionSlotGain(HandleFor(track), track.Id, scene);

    public void SetSlotGain(Track track, int scene, float gain) =>
        NativeMethods.SessionSetSlotGain(HandleFor(track), track.Id, scene, gain);

    public void LaunchSlot(Track track, int scene, float velocity) => EngineException.Check(
        NativeMethods.SessionLaunchSlotVel(HandleFor(track), track.Id, scene, velocity), nameof(LaunchSlot));

    public void ReleaseSlot(Track track, int scene) => EngineException.Check(
        NativeMethods.SessionReleaseSlot(HandleFor(track), track.Id, scene), nameof(ReleaseSlot));

    public void ReturnTrackToArrangement(Track track) => EngineException.Check(
        NativeMethods.SessionTrackBackToArrangement(HandleFor(track), track.Id), nameof(ReturnTrackToArrangement));

    /// <summary>Withdraw a launch before its quantization boundary. Returns false when no launch is pending.</summary>
    public bool CancelSlotLaunch(Track track, int scene) =>
        NativeMethods.SessionCancelSlotLaunch(HandleFor(track), track.Id, scene) == EngineResult.Ok;

    /// <summary>Withdraw the scene's pending launches and stops, follow action and tempo change.
    /// Returns false when no scene launch is pending.</summary>
    public bool CancelSceneLaunch(int scene) =>
        NativeMethods.SessionCancelSceneLaunch(_engine.Handle, scene) == EngineResult.Ok;

    /// <summary>Whether the slot has a pending launch, including a restart while it plays.
    /// For a group, checks its descendant tracks.</summary>
    public bool IsSlotLaunchQueued(Track track, int scene) =>
        NativeMethods.SessionSlotLaunchQueued(HandleFor(track), track.Id, scene) != 0;

    /// <summary>Whether a slot in the scene has a queued launch or its scene launch is pending.
    /// Includes scene launches that only queue stops.</summary>
    public bool IsSceneQueued(int scene) =>
        NativeMethods.SessionSceneQueued(_engine.Handle, scene) != 0;

    public void StopAll() => EngineException.Check(
        NativeMethods.SessionStopAll(_engine.Handle), nameof(StopAll));

    /// <summary>Land this track's Session recording. During a multi-track take the other tracks
    /// continue recording.</summary>
    public void StopRecordingSlot(Track track) => EngineException.Check(
        NativeMethods.SessionStopRecordSlot(HandleFor(track), track.Id), nameof(StopRecordingSlot));

    public int SlotToArrangement(Track track, int scene, double startBeat) =>
        NativeMethods.SessionSlotToArrangement(HandleFor(track), track.Id, scene, startBeat);

    public void CopyFromArrangement(Track track, int clipIndex, int scene) => EngineException.Check(
        NativeMethods.SessionFromArrangement(HandleFor(track), track.Id, clipIndex, scene), nameof(CopyFromArrangement));

    public bool CopyAudioFromArrangement(Track track, int clipIndex, int scene) =>
        NativeMethods.SessionAudioFromArrangement(HandleFor(track), track.Id, clipIndex, scene) == EngineResult.Ok;

    public bool TryGetAudioSlot(Track track, int scene, out SessionAudioSlotInfo info)
    {
        bool ok = NativeMethods.SessionGetAudioSlot(HandleFor(track), track.Id, scene, out var native) != 0;
        info = ok
            ? new SessionAudioSlotInfo(native.SampleId, native.LengthBeats, native.SourceOffsetFrames, native.LengthFrames, native.Gain)
            : default;
        return ok;
    }

    public bool AddAudioClip(Track track, int scene, string path, double lengthBeats, double sourceOffsetFrames, long lengthFrames, float gain)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return NativeMethods.SessionAddAudioClip(HandleFor(track), track.Id, scene, path,
            lengthBeats, sourceOffsetFrames, lengthFrames, gain) != 0;
    }

    /// <summary>Read the clip's properties. Returns false with a default value if the slot has no clip.</summary>
    public bool TryGetClipProps(Track track, int scene, out SessionClipProperties props)
    {
        bool ok = NativeMethods.SessionGetClipProps(HandleFor(track), track.Id, scene, out var native) != 0;
        props = ok
            ? new SessionClipProperties(native.Color, native.LaunchMode, native.QuantBeats, native.Legato != 0,
                native.Loop != 0, native.VelocityAmount, native.FollowA, native.FollowB,
                native.ChanceA, native.ChanceB, native.FollowBeats, native.JumpScene, native.FollowBypass != 0)
            : default;
        return ok;
    }

    public bool SetClipProps(Track track, int scene, SessionClipProperties props)
    {
        var native = new NativeSessionClipProps
        {
            Color = props.Color,
            LaunchMode = props.LaunchMode,
            QuantBeats = props.QuantBeats,
            Legato = props.Legato ? 1 : 0,
            Loop = props.Loop ? 1 : 0,
            VelocityAmount = props.VelocityAmount,
            FollowA = props.FollowA,
            FollowB = props.FollowB,
            ChanceA = props.ChanceA,
            ChanceB = props.ChanceB,
            FollowBeats = props.FollowBeats,
            JumpScene = props.JumpScene,
            FollowBypass = props.FollowBypass ? 1 : 0,
        };
        return NativeMethods.SessionSetClipProps(HandleFor(track), track.Id, scene, in native) == EngineResult.Ok;
    }

    public string GetClipName(Track track, int scene)
    {
        EngineHandle handle = HandleFor(track);
        return NativeText.ReadUtf8((b, c) => NativeMethods.SessionGetClipName(handle, track.Id, scene, b, c));
    }

    public void SetClipName(Track track, int scene, string name) =>
        NativeMethods.SessionSetClipName(HandleFor(track), track.Id, scene, name ?? "");

    public bool GetSlotStopButton(Track track, int scene) =>
        NativeMethods.SessionGetSlotStopButton(HandleFor(track), track.Id, scene) != 0;

    public void SetSlotStopButton(Track track, int scene, bool enabled) =>
        NativeMethods.SessionSetSlotStopButton(HandleFor(track), track.Id, scene, enabled ? 1 : 0);

    /// <summary>Read the length configured for the next take, including while a clip occupies the slot.
    /// Returns false if the scene has no slot for this setting.</summary>
    public bool TryGetSlotTakeLength(Track track, int scene, out SlotTakeLengthInfo value)
    {
        bool ok = NativeMethods.SessionGetSlotTakeLength(HandleFor(track), track.Id, scene, out var native) != 0;
        value = ok ? new SlotTakeLengthInfo((TakeLengthMode)native.Mode, native.Bars, native.Beats) : default;
        return ok;
    }

    /// <summary>Set the next take's length in one undo step. Returns false for an invalid slot or
    /// mode, or a fixed length outside one beat through 64 bars.</summary>
    public bool SetSlotTakeLength(Track track, int scene, SlotTakeLengthInfo value)
    {
        var native = new NativeSlotTakeLength { Mode = (int)value.Mode, Bars = value.Bars, Beats = value.Beats };
        return NativeMethods.SessionSetSlotTakeLength(HandleFor(track), track.Id, scene, in native) == EngineResult.Ok;
    }

    /// <summary>Length in beats of a fresh take, or zero to record until stopped.</summary>
    public double GetSlotTakeBeats(Track track, int scene) =>
        NativeMethods.SessionSlotTakeBeats(HandleFor(track), track.Id, scene);

    /// <summary>Read what the next take launches when it lands, including while a clip occupies the slot.
    /// Returns false if the scene has no slot for this setting.</summary>
    public bool TryGetSlotLandingRule(Track track, int scene, out SlotLandingRuleInfo value)
    {
        bool ok = NativeMethods.SessionGetSlotLandingRule(HandleFor(track), track.Id, scene, out var native) != 0;
        value = ok ? new SlotLandingRuleInfo((TakeLandingAction)native.Action, native.Scene, native.QuantBeats) : default;
        return ok;
    }

    /// <summary>Set the next take's landing rule in one undo step. Returns false for invalid slots,
    /// actions, target scenes or a launch quantum above 32 beats. A negative quantum uses the default.</summary>
    public bool SetSlotLandingRule(Track track, int scene, SlotLandingRuleInfo value)
    {
        var native = new NativeSlotLandingRule { Action = (int)value.Action, Scene = value.Scene, QuantBeats = value.QuantBeats };
        return NativeMethods.SessionSetSlotLandingRule(HandleFor(track), track.Id, scene, in native) == EngineResult.Ok;
    }

    public bool CopySlot(Track source, int sourceScene, Track destination, int destinationScene)
    {
        EngineHandle handle = HandleFor(source);
        ArgumentNullException.ThrowIfNull(destination);
        destination.EnsureOwnedBy(_engine);
        return NativeMethods.SessionCopySlot(handle, source.Id, sourceScene, destination.Id, destinationScene) == EngineResult.Ok;
    }

    public bool TryGetSceneProps(int scene, out SceneProperties props)
    {
        bool ok = NativeMethods.SessionGetSceneProps(_engine.Handle, scene, out var native) != 0;
        props = ok
            ? new SceneProperties(native.Color, native.Tempo, native.SigNum, native.SigDen, native.Follow, native.FollowBeats)
            : default;
        return ok;
    }

    public void SetSceneProps(int scene, SceneProperties props)
    {
        var native = new NativeSceneProps
        {
            Color = props.Color,
            Tempo = props.Tempo,
            SigNum = props.SigNumerator,
            SigDen = props.SigDenominator,
            Follow = props.Follow,
            FollowBeats = props.FollowBeats,
        };
        NativeMethods.SessionSetSceneProps(_engine.Handle, scene, in native);
    }

    public string GetSceneName(int scene) =>
        NativeText.ReadUtf8((b, c) => NativeMethods.SessionGetSceneName(_engine.Handle, scene, b, c));

    public void SetSceneName(int scene, string name) =>
        NativeMethods.SessionSetSceneName(_engine.Handle, scene, name ?? "");

    public int InsertScene(int at) => NativeMethods.SessionInsertScene(_engine.Handle, at);
    public int DuplicateScene(int scene) => NativeMethods.SessionDuplicateScene(_engine.Handle, scene);
    public int CaptureScene(int at) => NativeMethods.SessionCaptureScene(_engine.Handle, at);
    public bool MoveScene(int from, int to) => NativeMethods.SessionMoveScene(_engine.Handle, from, to) == EngineResult.Ok;

    public int GetPlayingSlot(Track track) => NativeMethods.SessionPlayingSlot(HandleFor(track), track.Id);
    public double GetSlotPosition(Track track) => NativeMethods.SessionSlotPosition(HandleFor(track), track.Id);
    public int RecordScene(int scene) => NativeMethods.SessionRecordScene(_engine.Handle, scene);

    public bool TryGetRecordTarget(out int trackId, out int scene, out double elapsedBeats) =>
        NativeMethods.SessionRecordTarget(_engine.Handle, out trackId, out scene, out elapsedBeats) != 0;

    public int ReadSlotPeaks(Track track, int scene, float[] outMinMax, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(outMinMax);
        return NativeMethods.SessionSlotPeaks(HandleFor(track), track.Id, scene, outMinMax,
            Math.Min(maxPoints, outMinMax.Length / 2));
    }

    public bool TakeSceneTempoChange(out double bpm, out int numerator, out int denominator) =>
        NativeMethods.SessionTakeSceneTempo(_engine.Handle, out bpm, out numerator, out denominator) != 0;

    /// <summary>Read the clips heard during an active Session performance take. For a nonempty
    /// destination, returns the total span count, which may exceed the capacity.</summary>
    public unsafe int ReadPassSpans(Span<SessionPassSpan> destination)
    {
        if (destination.IsEmpty)
            return 0;
        EngineHandle handle = _engine.Handle;
        NativePassSpan[]? rented = null;
        Span<NativePassSpan> native = destination.Length <= 64
            ? stackalloc NativePassSpan[destination.Length]
            : (rented = ArrayPool<NativePassSpan>.Shared.Rent(destination.Length)).AsSpan(0, destination.Length);
        try
        {
            int count;
            fixed (NativePassSpan* pointer = native)
                count = NativeMethods.SessionPassSpans(handle, pointer, native.Length);
            int limit = Math.Clamp(count, 0, destination.Length);
            for (int i = 0; i < limit; i++)
            {
                NativePassSpan span = native[i];
                destination[i] = new SessionPassSpan(span.TrackId, span.Slot, span.StartBeat, span.EndBeat,
                    span.SlotPos, span.Open != 0, span.Warped != 0);
            }
            return count;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativePassSpan>.Shared.Return(rented);
        }
    }

    public bool RunAudioRecordSelfTest() => NativeMethods.AudioRecordSelfTest(_engine.Handle) != 0;
    public bool RunSessionAudioRecordSelfTest() => NativeMethods.SessionAudioRecordSelfTest(_engine.Handle) != 0;
    public int RunSessionPassSelfTest() => NativeMethods.SessionPassSelfTest(_engine.Handle);
}

public readonly record struct SessionAudioSlotInfo(long SampleId, double LengthBeats, double SourceOffsetFrames,
    long LengthFrames, float Gain);

public readonly record struct SessionClipProperties(int Color, int LaunchMode, double QuantBeats, bool Legato,
    bool Loop, float VelocityAmount, int FollowA, int FollowB, int ChanceA, int ChanceB, double FollowBeats,
    int JumpScene, bool FollowBypass);

public enum TakeLengthMode { Global = 0, Open = 1, Fixed = 2 }

/// <summary>Length of the next take into a slot. Bars and beats apply in fixed mode.</summary>
public readonly record struct SlotTakeLengthInfo(TakeLengthMode Mode, int Bars = 0, int Beats = 0)
{
    public const int MaxBars = 64;
}

public enum TakeLandingAction { Off = 0, NextScene = 1, Scene = 2 }

/// <summary>What to launch after recording a new take. A negative quantum follows Session's launch quantization.</summary>
public readonly record struct SlotLandingRuleInfo(TakeLandingAction Action, int Scene = 0, double QuantBeats = -1)
{
    public static SlotLandingRuleInfo Off => new(TakeLandingAction.Off);
    public bool IsGlobalQuant => QuantBeats < 0;
}
public readonly record struct SceneProperties(int Color, double Tempo, int SigNumerator, int SigDenominator,
    int Follow, double FollowBeats);
public readonly record struct SessionPassSpan(int TrackId, int Slot, double StartBeat, double EndBeat,
    double SlotPosition, bool IsOpen, bool IsWarped);

/// <summary>How a session clip reacts to its launch button (Session P0).</summary>
public enum SessionLaunchMode { Trigger = 0, Gate = 1, Toggle = 2, Repeat = 3 }

/// <summary>What a session clip does once it has played its follow time (Session P0).</summary>
public enum SessionFollowAction { None = 0, Stop, Again, Previous, Next, First, Last, Any, Other, Jump }
