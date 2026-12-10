// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Playback and musical time for an engine. Mutations use the authoring thread.</summary>
public sealed class Transport
{
    private readonly Engine _engine;

    internal Transport(Engine engine) => _engine = engine;

    public double Bpm => NativeMethods.Bpm(_engine.Handle);
    public double PositionBeats => NativeMethods.PositionBeats(_engine.Handle);
    public bool IsPlaying => NativeMethods.IsPlaying(_engine.Handle) != 0;

    public void Play() => EngineException.Check(NativeMethods.Play(_engine.Handle), nameof(Play));
    public void Stop() => EngineException.Check(NativeMethods.StopTransport(_engine.Handle), nameof(Stop));
    public void Seek(double beat) => EngineException.Check(NativeMethods.Seek(_engine.Handle, beat), nameof(Seek));
    public void SetBpm(double bpm) => EngineException.Check(NativeMethods.SetBpm(_engine.Handle, bpm), nameof(SetBpm));

    /// <summary>Read the last coherent rendered block for display interpolation.</summary>
    public bool TryGetSnapshot(out TransportSnapshot snapshot)
    {
        if (NativeMethods.GetTransportSnapshot(_engine.Handle, out var value) == 0)
        {
            snapshot = default;
            return false;
        }

        snapshot = new TransportSnapshot(value.StartBeat, value.PositionBeats, value.Bpm, value.LoopStart,
            value.LoopEnd, value.DurationSeconds, value.ElapsedSeconds, value.Playing != 0, value.Looping != 0);
        return true;
    }
}

/// <summary>A coherent block snapshot for display. Musical positions are measured in beats.</summary>
public readonly record struct TransportSnapshot(double StartBeat, double PositionBeats, double Bpm, double LoopStart,
    double LoopEnd, double DurationSeconds, double ElapsedSeconds, bool IsPlaying, bool IsLooping);
