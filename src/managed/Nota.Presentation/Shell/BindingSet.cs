// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>
/// What a window has attached to things that outlive it (#1247, 012): each event handler and
/// callback it set, with how to take it back. <see cref="Dispose"/> releases them all once,
/// newest first, and anything bound after that is released at once.
/// </summary>
public sealed class BindingSet : IDisposable
{
    private readonly List<Action> _releases = new();

    /// <summary>How many bindings are held.</summary>
    public int Count => _releases.Count;

    public bool IsDisposed { get; private set; }

    /// <summary>Subscribes a handler and keeps the way to unsubscribe it. After disposal it
    /// does not subscribe.</summary>
    public void On<T>(T handler, Action<T> add, Action<T> remove) where T : Delegate
    {
        if (IsDisposed) return;
        add(handler);
        _releases.Add(() => remove(handler));
    }

    /// <summary>Sets a callback slot. On release the slot gets <paramref name="empty"/> back,
    /// unless something else has replaced the value since.</summary>
    public void Set<T>(T value, Func<T> get, Action<T> set, T empty) where T : class
    {
        if (IsDisposed) return;
        set(value);
        _releases.Add(() =>
        {
            if (ReferenceEquals(get(), value)) set(empty);
        });
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        for (int i = _releases.Count - 1; i >= 0; i--) _releases[i]();
        _releases.Clear();
    }
}
