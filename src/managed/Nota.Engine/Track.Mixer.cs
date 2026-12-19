// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public readonly record struct TrackMuteSolo(bool IsMuted, bool IsSoloed, bool MuteBeforeSolo);

public sealed partial class Track
{
    /// <summary>The user Mute/Solo pair plus the Mute saved while Solo temporarily overrides it.</summary>
    public TrackMuteSolo CaptureMuteSolo()
    {
        EnsureAvailable();
        bool available = TryGetSnapshot(out var state);
        return new TrackMuteSolo(state.IsMuted, state.IsSoloed,
            available && state.IsSoloed && ReadMuteBeforeSolo(_engine, Id));
    }

    /// <summary>Restore a captured user Mute/Solo pair; both on is rejected.</summary>
    public void ApplyMuteSolo(TrackMuteSolo state)
    {
        if (state.IsMuted && state.IsSoloed)
            throw new ArgumentException("Mute and Solo are mutually exclusive.", nameof(state));
        EnsureAvailable();
        SetSolo(false);
        SetMute(false);
        if (state.IsMuted) SetMute(true);
        else if (state.IsSoloed) SetSolo(true);
        EngineException.Check(WriteMuteBeforeSolo(_engine, Id, state.IsSoloed && state.MuteBeforeSolo),
            nameof(ApplyMuteSolo));
    }

    public void SetVolume(float volume)
    {
        EnsureAvailable();
        EngineException.Check(WriteVolume(_engine, Id, volume), nameof(SetVolume));
    }

    public void SetMute(bool muted)
    {
        EnsureAvailable();
        bool wasSoloed = TryGetSnapshot(out var state) && state.IsSoloed;
        if (muted)
        {
            if (wasSoloed)
                EngineException.Check(WriteSolo(_engine, Id, false), nameof(SetMute));
            EngineException.Check(WriteMute(_engine, Id, true), nameof(SetMute));
            EngineException.Check(WriteMuteBeforeSolo(_engine, Id, false), nameof(SetMute));
            return;
        }
        EngineException.Check(WriteMute(_engine, Id, false), nameof(SetMute));
        if (!wasSoloed)
            EngineException.Check(WriteMuteBeforeSolo(_engine, Id, false), nameof(SetMute));
    }

    public void SetSolo(bool soloed)
    {
        EnsureAvailable();
        bool wasSoloed = TryGetSnapshot(out var state) && state.IsSoloed;
        if (soloed)
        {
            if (wasSoloed)
            {
                EngineException.Check(WriteSolo(_engine, Id, true), nameof(SetSolo));
                return;
            }
            bool savedMute = state.IsMuted;
            if (state.IsMuted)
                EngineException.Check(WriteMute(_engine, Id, false), nameof(SetSolo));
            EngineException.Check(WriteSolo(_engine, Id, true), nameof(SetSolo));
            EngineException.Check(WriteMuteBeforeSolo(_engine, Id, savedMute), nameof(SetSolo));
            return;
        }
        if (!wasSoloed)
        {
            EngineException.Check(WriteSolo(_engine, Id, false), nameof(SetSolo));
            EngineException.Check(WriteMuteBeforeSolo(_engine, Id, false), nameof(SetSolo));
            return;
        }
        bool restoreMute = ReadMuteBeforeSolo(_engine, Id);
        EngineException.Check(WriteSolo(_engine, Id, false), nameof(SetSolo));
        EngineException.Check(WriteMuteBeforeSolo(_engine, Id, false), nameof(SetSolo));
        if (restoreMute)
            EngineException.Check(WriteMute(_engine, Id, true), nameof(SetSolo));
    }

    public void SetArmed(bool armed)
    {
        EnsureAvailable();
        EngineException.Check(WriteArmed(_engine, Id, armed), nameof(SetArmed));
    }

    public void SetCue(bool enabled)
    {
        EnsureAvailable();
        EngineException.Check(WriteCue(_engine, Id, enabled), nameof(SetCue));
    }

    public bool IsCued
    {
        get { EnsureAvailable(); return ReadCue(_engine, Id); }
    }

    /// <summary>Set the post-fader send level in linear gain for the given return bus.</summary>
    public void SetSend(int bus, float gain)
    {
        EnsureAvailable();
        EngineException.Check(WriteSend(_engine, Id, bus, gain), nameof(SetSend));
    }

    public float GetSend(int bus)
    {
        EnsureAvailable();
        return ReadSend(_engine, Id, bus);
    }

    private static EngineResult WriteVolume(Engine engine, int id, float volume) => NativeMethods.SetTrackVolume(engine.Handle, id, volume);
    private static EngineResult WriteMute(Engine engine, int id, bool mute) => NativeMethods.SetTrackMute(engine.Handle, id, mute ? 1 : 0);
    private static EngineResult WriteSolo(Engine engine, int id, bool solo) => NativeMethods.SetTrackSolo(engine.Handle, id, solo ? 1 : 0);
    private static EngineResult WriteMuteBeforeSolo(Engine engine, int id, bool on) =>
        NativeMethods.SetTrackMuteBeforeSolo(engine.Handle, id, on ? 1 : 0);
    private static bool ReadMuteBeforeSolo(Engine engine, int id) => NativeMethods.GetTrackMuteBeforeSolo(engine.Handle, id) != 0;
    private static EngineResult WriteArmed(Engine engine, int id, bool armed) => NativeMethods.SetTrackArmed(engine.Handle, id, armed ? 1 : 0);
    private static EngineResult WriteCue(Engine engine, int id, bool enabled) => NativeMethods.SetTrackCue(engine.Handle, id, enabled ? 1 : 0);
    private static bool ReadCue(Engine engine, int id) => NativeMethods.GetTrackCue(engine.Handle, id) == 1;
    private static EngineResult WriteSend(Engine engine, int id, int bus, float gain) => NativeMethods.SetTrackSend(engine.Handle, id, bus, gain);
    private static float ReadSend(Engine engine, int id, int bus) => NativeMethods.GetTrackSend(engine.Handle, id, bus);
}
