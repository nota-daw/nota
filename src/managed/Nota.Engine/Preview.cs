// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Preview audio and render detached preset auditions.</summary>
public sealed class Preview
{
    private readonly Engine _engine;

    internal Preview(Engine engine) => _engine = engine;

    public bool IsPlaying => NativeMethods.PreviewActive(_engine.Handle) != 0;
    public double PositionSeconds => NativeMethods.PreviewPosition(_engine.Handle);

    public void PlayFile(string path) => EngineException.Check(NativeMethods.PreviewFile(_engine.Handle, path), nameof(PlayFile));

    public void PlayFile(string path, double startSeconds) => EngineException.Check(
        NativeMethods.PreviewFileAt(_engine.Handle, path, startSeconds), nameof(PlayFile));

    public void SetLoop(bool enabled) => EngineException.Check(
        NativeMethods.SetPreviewLoop(_engine.Handle, enabled ? 1 : 0), nameof(SetLoop));

    public void SetGain(float gain) => EngineException.Check(NativeMethods.SetPreviewGain(_engine.Handle, gain), nameof(SetGain));

    public int ReadScope(float[] output) => NativeMethods.PreviewScope(_engine.Handle, output, Math.Min(output.Length, 4096));

    public void Stop() => EngineException.Check(NativeMethods.StopPreview(_engine.Handle), nameof(Stop));

    public bool RunSelfTest() => NativeMethods.PreviewSelfTest(_engine.Handle) != 0;

    public void SetAuditionTrack(Track? track)
    {
        track?.EnsureOwnedBy(_engine);
        SetAuditionTrack(track?.Id ?? -1);
    }

    public void SetAuditionTrack(int trackId) => NativeMethods.SetAuditionTrack(_engine.Handle, trackId);

    public AuditionRig CreateAuditionRig()
    {
        double sampleRate = NativeMethods.SampleRate(_engine.Handle);
        return new AuditionRig(sampleRate > 0 ? sampleRate : 48_000);
    }

    /// <summary>Cache a rendered audition on the engine's authoring thread.</summary>
    public bool StoreAudition(AuditionRig rig, string key) =>
        NativeMethods.AuditionStore(_engine.Handle, rig.Handle, key) == EngineResult.Ok;

    public bool IsAuditionCached(string key) => NativeMethods.AuditionCached(_engine.Handle, key) != 0;

    public bool PlayAudition(string key, double startSeconds = 0) =>
        NativeMethods.PreviewCachedAt(_engine.Handle, key, startSeconds) != 0;
}
