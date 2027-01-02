// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Volume / pan / master-volume edits that land in the undo history (specs/009-mix-param-undo).
// A gesture is opened on the engine, the value is set through the plain setter, and the
// gesture is closed — one undo step for whatever changed. Used for one-off edits that have no
// press/release of their own: an MCP call, a reset, a typed value. Internal callers (load,
// freeze, the template, automation) keep using the plain setters and never make steps.

using System;
using System.Collections.Generic;
using Nota.Engine;

namespace Nota.Application.Editing;

public static class MixEdit
{
    /// <summary>Runs <paramref name="set"/> as one undo step over <paramref name="target"/>.</summary>
    public static void Step(Mixer mixer, Action set, MixGestureTarget target)
    {
        int handle = mixer.BeginMixGesture(target);
        try { set(); }
        finally { mixer.EndMixGesture(handle); }
    }

    /// <summary>Runs <paramref name="set"/> as one undo step over <paramref name="targets"/>.</summary>
    public static void Step(Mixer mixer, EditHistory history, Action set, params MixGestureTarget[] targets)
    {
        if (targets.Length <= MaxGestureTargets)
        {
            int handle = mixer.BeginMixGesture(targets);
            try { set(); }
            finally { mixer.EndMixGesture(handle); }
            return;
        }
        history.BeginGroup();
        var handles = new List<int>();
        try
        {
            for (int i = 0; i < targets.Length; i += MaxGestureTargets)
                handles.Add(mixer.BeginMixGesture(targets.AsSpan(i, Math.Min(MaxGestureTargets, targets.Length - i))));
            set();
        }
        finally
        {
            foreach (int h in handles) mixer.EndMixGesture(h);
            history.EndGroup();
        }
    }

    /// <summary>The most targets one engine gesture takes (<c>nota_mix_gesture_begin</c>).</summary>
    public const int MaxGestureTargets = 64;
}

/// <summary>A gesture held by one control or source: <see cref="Begin"/> on press,
/// <see cref="End"/> on release, and <see cref="Change"/> for every value — inside an open
/// gesture it just sets, outside one (double-click reset, typed value) it is a one-off step.</summary>
public sealed class MixGesture
{
    private readonly Mixer _mixer;
    private readonly EditHistory? _history;
    private readonly MixGestureTarget _singleTarget;
    private readonly MixGestureTarget[]? _targets;
    private int _handle;
    private long _projectGeneration;

    public MixGesture(Mixer mixer, MixGestureTarget target)
    {
        _mixer = mixer;
        _singleTarget = target;
    }

    public MixGesture(Mixer mixer, EditHistory history, params MixGestureTarget[] targets)
    {
        _mixer = mixer;
        _history = history;
        _targets = targets;
    }

    public bool IsOpen => _handle != 0 && _mixer.IsCurrentProject(_projectGeneration);

    public void Begin()
    {
        if (IsOpen) return;
        _projectGeneration = _mixer.ProjectGeneration;
        _handle = BeginGesture();
    }

    public void End()
    {
        int handle = IsOpen ? _handle : 0;
        _handle = 0;
        if (handle != 0) _mixer.EndMixGesture(handle);
    }

    public void Change(Action set)
    {
        if (IsOpen) { set(); return; }
        if (_targets is null) MixEdit.Step(_mixer, set, _singleTarget);
        else MixEdit.Step(_mixer, _history!, set, _targets);
    }

    /// <summary><see cref="Change(Action)"/> without a closure per value: pass the value and a
    /// setter delegate made once — a fader drag then allocates nothing per move.</summary>
    public void Change<T>(T value, Action<T> set)
    {
        if (IsOpen) { set(value); return; }
        int handle = BeginGesture();
        try { set(value); }
        finally { _mixer.EndMixGesture(handle); }
    }

    private int BeginGesture() => _targets is null
        ? _mixer.BeginMixGesture(_singleTarget)
        : _mixer.BeginMixGesture(_targets);
}

/// <summary>A stream of values with no press/release (a MIDI controller knob): the first
/// <see cref="Touch"/> opens a gesture and <see cref="Poll"/> ends it once no touch came for
/// <c>pause</c> — one undo step per movement. Time is passed in (milliseconds, any monotonic
/// clock), so the caller's tick drives it and a test can too.</summary>
public sealed class MixMovement
{
    private readonly MixGesture _gesture;
    private readonly long _pauseMs;
    private long _lastMs;

    public MixMovement(Mixer mixer, MixGestureTarget target, TimeSpan pause)
    {
        _gesture = new(mixer, target);
        _pauseMs = (long)pause.TotalMilliseconds;
    }

    public bool IsOpen => _gesture.IsOpen;

    /// <summary>Open the gesture before the first value, so what starts with the movement (an
    /// automation write) is part of its undo step.</summary>
    public void Begin(long nowMs)
    {
        _gesture.Begin();
        _lastMs = nowMs;
    }

    public void Touch(Action set, long nowMs)
    {
        Begin(nowMs);
        set();
    }

    public void Poll(long nowMs)
    {
        if (_gesture.IsOpen && nowMs - _lastMs >= _pauseMs) _gesture.End();
    }

    public void End() => _gesture.End();
}
