// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Tempo reads. The tempo itself is the master track's Tempo automation lane (specs/099);
// these convert through the map the engine derives from it. Also the master pan (PR 2).

using ManagedEngineException = Nota.Engine.EngineException;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public bool IsTempoAutomated { get { ThrowIfDisposed(); return _engine.Transport.IsTempoAutomated; } }
    public double BeatToSeconds(double beat) { ThrowIfDisposed(); return _engine.Transport.BeatToSeconds(beat); }
    public double SecondsToBeat(double seconds) { ThrowIfDisposed(); return _engine.Transport.SecondsToBeat(seconds); }
    public double TempoAt(double beat) { ThrowIfDisposed(); return _engine.Transport.TempoAt(beat); }
    /// <summary>Device-free engine self-test of the master Tempo lane → tempo map; 0 = pass.</summary>
    public int TempoLaneSelfTest() { ThrowIfDisposed(); return _engine.Transport.RunTempoLaneSelfTest(); }

    // Master pan (specs/099 PR 2).
    public void SetMasterPan(float pan)
    {
        ThrowIfDisposed();
        try { _engine.Mixer.SetMasterPan(pan); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public float MasterPan { get { ThrowIfDisposed(); return _engine.Mixer.MasterPan; } }
    public int MasterAutomationSelfTest() { ThrowIfDisposed(); return _engine.Mixer.RunMasterAutomationSelfTest(); }
}
