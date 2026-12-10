// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Preview audio and render detached preset auditions.</summary>
public sealed class Preview
{
    private readonly Engine _engine;

    internal Preview(Engine engine) => _engine = engine;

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
