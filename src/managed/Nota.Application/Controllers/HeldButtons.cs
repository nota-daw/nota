// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Controllers;

/// <summary>
/// The hardware buttons that are down and what each one pressed. A press and its release reach the target
/// once: a swept CC sends many values past the half-way point, and a button can go away while it is down
/// (its mapping is removed, its controller is unplugged).
/// </summary>
public sealed class HeldButtons<TButton, TTarget>(Action<TTarget, float> press, Action<TTarget> release) where TButton : notnull
{
    private readonly Dictionary<TButton, TTarget> _held = new();

    /// <summary>The button is up or down now. True when this is a new press.</summary>
    public bool Set(TButton button, TTarget target, bool down, float velocity = 1f)
    {
        if (!down) LetGo(button);
        if (!down || !_held.TryAdd(button, target)) return false;
        press(target, velocity);
        return true;
    }

    /// <summary>Releases what the button pressed, whatever it would press now.</summary>
    public void LetGo(TButton button)
    {
        if (_held.Remove(button, out var target)) release(target);
    }

    public void LetGo(Func<TButton, bool> which)
    {
        foreach (var button in _held.Keys.Where(which).ToArray()) LetGo(button);
    }

    /// <summary>What the buttons pressed moved: the release follows it. A new press goes where the button points.</summary>
    public void Move(Func<TTarget, TTarget> map)
    {
        foreach (var (button, target) in _held.ToArray()) _held[button] = map(target);
    }

    /// <summary>Another project is open: its targets are not the ones that were pressed.</summary>
    public void Forget() => _held.Clear();
}
