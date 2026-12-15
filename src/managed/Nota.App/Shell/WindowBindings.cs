// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What the main window attaches to services and static events that outlive it (#1247, 012):
// handlers and callback slots go through one BindingSet, released once when the window
// closes, before its view model is disposed.

using System;
using Nota.Presentation.Shell;

namespace Nota.App;

internal sealed class WindowBindings : IDisposable
{
    private readonly BindingSet _set = new();

    /// <summary>Subscribes for as long as the window lives.</summary>
    public void Listen<T>(T handler, Action<T> add, Action<T> remove) where T : Delegate
        => _set.On(handler, add, remove);

    /// <summary>Fills a callback slot for as long as the window lives; on close the slot
    /// gets <paramref name="empty"/> back unless something replaced the value.</summary>
    public void Provide<T>(T value, Func<T?> get, Action<T?> set, T? empty = null) where T : class
        => _set.Set(value, () => get()!, v => set(v), empty!);

    public void Dispose() => _set.Dispose();
}
