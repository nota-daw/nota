// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Track
{
    public void SetVolume(float volume)
    {
        EnsureAvailable();
        EngineException.Check(WriteVolume(_engine, Id, volume), nameof(SetVolume));
    }

    public void SetMute(bool muted)
    {
        EnsureAvailable();
        EngineException.Check(WriteMute(_engine, Id, muted), nameof(SetMute));
    }

    public void SetSolo(bool soloed)
    {
        EnsureAvailable();
        EngineException.Check(WriteSolo(_engine, Id, soloed), nameof(SetSolo));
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

    internal static EngineResult WriteVolume(Engine engine, int id, float volume) => NativeMethods.SetTrackVolume(engine.Handle, id, volume);
    internal static EngineResult WriteMute(Engine engine, int id, bool mute) => NativeMethods.SetTrackMute(engine.Handle, id, mute ? 1 : 0);
    internal static EngineResult WriteSolo(Engine engine, int id, bool solo) => NativeMethods.SetTrackSolo(engine.Handle, id, solo ? 1 : 0);
    internal static EngineResult WriteArmed(Engine engine, int id, bool armed) => NativeMethods.SetTrackArmed(engine.Handle, id, armed ? 1 : 0);
    internal static EngineResult WriteCue(Engine engine, int id, bool enabled) => NativeMethods.SetTrackCue(engine.Handle, id, enabled ? 1 : 0);
    internal static bool ReadCue(Engine engine, int id) => NativeMethods.GetTrackCue(engine.Handle, id) == 1;
    internal static EngineResult WriteSend(Engine engine, int id, int bus, float gain) => NativeMethods.SetTrackSend(engine.Handle, id, bus, gain);
    internal static float ReadSend(Engine engine, int id, int bus) => NativeMethods.GetTrackSend(engine.Handle, id, bus);
}
