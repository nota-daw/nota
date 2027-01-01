// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;

/// <summary>
/// Double-clicks that do not depend on how fast the machine is (#1422). Avalonia counts presses by the
/// time between them, and a headless window stamps its input from a stopwatch of its own. It also lays
/// out and renders around every press, so on a slow machine one press can outlast the double-click time.
/// While this is held the window's stopwatch stands still: the first press is a single click, and each
/// one after it at the same place counts on (2, 3, 4…) however long the work between them takes.
/// </summary>
internal sealed class ClickClock : IDisposable
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private readonly Stopwatch _clock;
    private readonly IMouseDevice _mouse;

    private ClickClock(TopLevel window)
    {
        object impl = typeof(TopLevel).GetProperty("PlatformImpl", Private | BindingFlags.Public)!.GetValue(window)
            ?? throw new ObjectDisposedException(window.GetType().Name);
        // Avalonia has no public way to set the input time. A renamed field fails here, not as a flaky check.
        _clock = (Stopwatch)Field(impl.GetType(), "_st").GetValue(impl)!;
        _mouse = (IMouseDevice)impl.GetType().GetProperty("MouseDevice")!.GetValue(impl)!;
        _clock.Stop();
        ForgetPresses();
    }

    public static ClickClock Hold(TopLevel window) => new(window);

    /// <summary>The next press after it is a single click again.</summary>
    public void Dispose()
    {
        ForgetPresses();
        _clock.Start();
    }

    private void ForgetPresses() => Field(typeof(MouseDevice), "_clickCount").SetValue(_mouse, 0);

    private static FieldInfo Field(Type type, string name) => type.GetField(name, Private)
        ?? throw new MissingFieldException(type.FullName, name);
}
