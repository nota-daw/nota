// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Transport
{
    private readonly int[] _clickSoundRequests = new int[2];

    public ClickDestination ClickDestination => (ClickDestination)NativeMethods.ClickDestination(_engine.Handle);

    public void SetMetronome(bool enabled) => EngineException.Check(
        NativeMethods.SetMetronome(_engine.Handle, enabled ? 1 : 0), nameof(SetMetronome));

    /// <summary>Audition one meter region repeatedly while stopped. Null cancels the preview.</summary>
    public void SetClickPreview(int? regionBar)
    {
        if (regionBar < 0) throw new ArgumentOutOfRangeException(nameof(regionBar));
        EngineException.Check(NativeMethods.SetClickPreview(_engine.Handle, regionBar ?? -1), nameof(SetClickPreview));
    }

    /// <summary>The current zero-based click preview step, or -1 while idle.</summary>
    public int ClickPreviewStep => NativeMethods.ClickPreviewStep(_engine.Handle);

    public void SetClickDestination(ClickDestination destination) => EngineException.Check(
        NativeMethods.SetClickDestination(_engine.Handle, (int)destination), nameof(SetClickDestination));

    public void SetClickVolume(float gain) => EngineException.Check(
        NativeMethods.SetClickVolume(_engine.Handle, gain), nameof(SetClickVolume));

    /// <summary>Load the selected click sound. A null path restores the built-in click.</summary>
    public bool SetClickSound(bool strong, string? path)
    {
        ObjectDisposedException.ThrowIf(_engine.IsDisposed, _engine);
        int voice = strong ? 1 : 0;
        int request = Interlocked.Increment(ref _clickSoundRequests[voice]);
        IntPtr sound = path is null ? IntPtr.Zero : NativeMethods.PrepareClickSound(path);
        return PublishClickSound(voice, request, path, sound);
    }

    /// <summary>Decode on a worker and publish on the caller's authoring context.</summary>
    public async Task<bool> SetClickSoundAsync(bool strong, string? path)
    {
        ObjectDisposedException.ThrowIf(_engine.IsDisposed, _engine);
        int voice = strong ? 1 : 0;
        int request = Interlocked.Increment(ref _clickSoundRequests[voice]);
        IntPtr sound = path is null ? IntPtr.Zero : await Task.Run(() => NativeMethods.PrepareClickSound(path));
        return PublishClickSound(voice, request, path, sound);
    }

    private bool PublishClickSound(int voice, int request, string? path, IntPtr sound)
    {
        try
        {
            return !_engine.IsDisposed && request == Volatile.Read(ref _clickSoundRequests[voice]) &&
                (path is null || sound != IntPtr.Zero) &&
                NativeMethods.SetClickSound(_engine.Handle, voice, sound) == EngineResult.Ok;
        }
        catch (ObjectDisposedException) when (_engine.IsDisposed)
        {
            return false;
        }
        finally
        {
            if (sound != IntPtr.Zero) NativeMethods.DestroyClickSound(sound);
        }
    }
}

public enum ClickDestination { Main = 0, Cue = 1, MainAndCue = 2 }
