// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>UI-thread lifetime of imports. New/Open replaces the graph, while exit
/// must wait for workers from every graph before disposing engine services.</summary>
public sealed class ImportSession
{
    private readonly List<Task> _active = [];
    private CancellationTokenSource? _shutdown;
    private int _project;
    public bool Accepting { get; private set; } = true;

    public void ChangeProject() => _project++;

    public AudioTarget BeginAudio(bool ownsTrack, Func<bool> available, CancellationToken shutdown)
    {
        int project = _project;
        return new AudioTarget(ownsTrack, () => project == _project, available, shutdown);
    }

    public async Task RunAsync(Func<CancellationToken, Task> start)
    {
        if (!Accepting) return;
        _shutdown ??= new CancellationTokenSource();
        var work = start(_shutdown.Token);
        _active.Add(work);
        try { await work; }
        finally { _active.Remove(work); }
    }

    /// <summary>Decode on a worker, always finishing through the caller's UI queue. A decode
    /// that ends before it is awaited would otherwise place its clip inside the call that
    /// started it, before that caller could cancel the import or see it pending.</summary>
    public static async Task<T> DecodeAsync<T>(Func<T> decode)
        => await Task.Run(decode).ConfigureAwait(
            ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.ContinueOnCapturedContext);

    public async Task StopAsync()
    {
        Accepting = false;
        if (_shutdown is null) return;
        var shutdown = _shutdown;
        _shutdown = null;
        shutdown.Cancel();
        try { await Task.WhenAll(_active); }
        finally { shutdown.Dispose(); }
    }
}

/// <summary>Shutdown still allows cleanup in the current graph. A track ID from a
/// previous graph must never be looked up in its replacement.</summary>
public sealed class AudioTarget(bool ownsTrack, Func<bool> current, Func<bool> available, CancellationToken shutdown) : IDisposable
{
    private readonly CancellationTokenSource _decode = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
    private bool _finished;
    public CancellationToken Token => _decode.Token;
    public bool CurrentProject => current();
    private bool CurrentTrack => CurrentProject && available();
    public bool Alive() => !_finished && !_decode.IsCancellationRequested && CurrentTrack;

    // Progress<T> posts to the UI queue. A final tick can arrive after disposal.
    public bool AcceptProgress()
    {
        if (_finished) return false;
        if (Alive()) return true;
        _decode.Cancel();
        return false;
    }

    public void Dispose()
    {
        _finished = true;
        _decode.Dispose();
    }

    public bool RemoveEmptyTrack(bool placed) => !placed && ownsTrack && CurrentTrack;
}
