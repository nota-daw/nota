// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>Coalesce settings edits while the driver owns its control panel.
/// The service clock consumes the pending restart once the panel closes.</summary>
public sealed class AudioDeviceChanges
{
    private bool _pending;
    public bool Applying { get; private set; }
    public double RefusedSampleRate { get; private set; }

    public void Defer()
    {
        _pending = true;
        RefusedSampleRate = 0;
    }

    public bool Pending => _pending;

    public bool TakePending(bool panelOpen)
    {
        if (!_pending || panelOpen) return false;
        _pending = false;
        return true;
    }

    public void Apply(Action restart)
    {
        Applying = true;
        try { restart(); }
        finally { Applying = false; }
    }

    public void RecordRate(double requested, bool asio, double configured)
        => RefusedSampleRate = requested > 0 && asio && configured == 0 ? requested : 0;
}
