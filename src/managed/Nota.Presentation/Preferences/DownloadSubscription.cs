// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Preferences;

public interface IDownloadEvents
{
    event Action? Changed;
    event Action? ProgressChanged;
}

/// <summary>The window owns its listeners. Closing it leaves the shared job running.</summary>
public static class DownloadSubscription
{
    public static IDisposable Listen(IDownloadEvents jobs, Action rebuild, Action progress)
    {
        var listeners = new Shell.BindingSet();
        listeners.On(rebuild, h => jobs.Changed += h, h => jobs.Changed -= h);
        listeners.On(progress, h => jobs.ProgressChanged += h, h => jobs.ProgressChanged -= h);
        return listeners;
    }
}
