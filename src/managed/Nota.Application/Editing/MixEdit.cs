// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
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
    public static void Step(Nota.Engine.Engine engine, Action set, MixGestureTarget target)
    {
        int handle = engine.Mixer.BeginMixGesture(target);
        try { set(); }
        finally { engine.Mixer.EndMixGesture(handle); }
    }

    /// <summary>Runs <paramref name="set"/> as one undo step over <paramref name="targets"/>.</summary>
    public static void Step(Nota.Engine.Engine engine, Action set, params MixGestureTarget[] targets)
    {
        if (targets.Length <= MaxGestureTargets)
        {
            int handle = engine.Mixer.BeginMixGesture(targets);
            try { set(); }
            finally { engine.Mixer.EndMixGesture(handle); }
            return;
        }
        engine.History.BeginGroup();
        var handles = new List<int>();
        try
        {
            for (int i = 0; i < targets.Length; i += MaxGestureTargets)
                handles.Add(engine.Mixer.BeginMixGesture(targets.AsSpan(i, Math.Min(MaxGestureTargets, targets.Length - i))));
            set();
        }
        finally
        {
            foreach (int h in handles) engine.Mixer.EndMixGesture(h);
            engine.History.EndGroup();
        }
    }

    /// <summary>Runs <paramref name="set"/> as one undo step over <paramref name="targets"/>.</summary>
    public static void Step(IAudioEngine engine, Action set, params MixTarget[] targets)
    {
        if (targets.Length <= MaxGestureTargets)
        {
            int handle = engine.BeginMixGesture(targets);
            try { set(); }
            finally { engine.EndMixGesture(handle); }
            return;
        }
        // More targets than one gesture holds (a plug-in's whole parameter set, specs/016):
        // several gestures inside an undo group still undo as one step.
        engine.BeginUndoGroup();
        var handles = new List<int>();
        try
        {
            for (int i = 0; i < targets.Length; i += MaxGestureTargets)
                handles.Add(engine.BeginMixGesture(targets[i..Math.Min(targets.Length, i + MaxGestureTargets)]));
            set();
        }
        finally
        {
            foreach (int h in handles) engine.EndMixGesture(h);
            engine.EndUndoGroup();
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
    private readonly Nota.Engine.Engine? _directEngine;
    private readonly Func<MixGestureTarget[]>? _directTargets;
    private readonly MixGestureTarget _singleTarget;
    private readonly bool _hasSingleTarget;
    private readonly IAudioEngine? _legacyEngine;
    private readonly Func<MixTarget[]>? _legacyTargets;
    private int _handle;
    private long _projectGeneration;

    public MixGesture(Nota.Engine.Engine engine, MixGestureTarget target)
    {
        _directEngine = engine ?? throw new ArgumentNullException(nameof(engine));
        _singleTarget = target;
        _hasSingleTarget = true;
    }

    public MixGesture(Nota.Engine.Engine engine, Func<MixGestureTarget[]> targets)
    {
        _directEngine = engine ?? throw new ArgumentNullException(nameof(engine));
        _directTargets = targets ?? throw new ArgumentNullException(nameof(targets));
    }

    public MixGesture(Nota.Engine.Engine engine, params MixGestureTarget[] targets)
        : this(engine, () => targets) { }

    public MixGesture(IAudioEngine engine, Func<MixTarget[]> targets)
    {
        _legacyEngine = engine;
        _legacyTargets = targets;
    }

    public MixGesture(IAudioEngine engine, params MixTarget[] targets) : this(engine, () => targets) { }

    public bool IsOpen => _handle != 0 && (_directEngine is null
        || (!_directEngine.IsDisposed && _directEngine.ProjectGeneration == _projectGeneration));

    public void Begin()
    {
        if (IsOpen) return;
        if (_directEngine is not null)
        {
            _projectGeneration = _directEngine.ProjectGeneration;
            _handle = _hasSingleTarget
                ? _directEngine.Mixer.BeginMixGesture(_singleTarget)
                : _directEngine.Mixer.BeginMixGesture(_directTargets!());
            return;
        }
        _handle = _legacyEngine!.BeginMixGesture(_legacyTargets!());
    }

    public void End()
    {
        int handle = IsOpen ? _handle : 0;
        _handle = 0;
        if (handle == 0) return;
        if (_directEngine is not null) _directEngine.Mixer.EndMixGesture(handle);
        else _legacyEngine!.EndMixGesture(handle);
    }

    public void Change(Action set)
    {
        if (IsOpen) { set(); return; }
        if (_directEngine is not null)
        {
            if (_hasSingleTarget) MixEdit.Step(_directEngine, set, _singleTarget);
            else MixEdit.Step(_directEngine, set, _directTargets!());
            return;
        }
        MixEdit.Step(_legacyEngine!, set, _legacyTargets!());
    }

    /// <summary><see cref="Change(Action)"/> without a closure per value: pass the value and a
    /// setter delegate made once — a fader drag then allocates nothing per move.</summary>
    public void Change<T>(T value, Action<T> set)
    {
        if (IsOpen) { set(value); return; }
        if (_directEngine is not null)
        {
            int handle = _hasSingleTarget
                ? _directEngine.Mixer.BeginMixGesture(_singleTarget)
                : _directEngine.Mixer.BeginMixGesture(_directTargets!());
            try { set(value); }
            finally { _directEngine.Mixer.EndMixGesture(handle); }
            return;
        }
        int legacyHandle = _legacyEngine!.BeginMixGesture(_legacyTargets!());
        try { set(value); }
        finally { _legacyEngine.EndMixGesture(legacyHandle); }
    }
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

    public MixMovement(Nota.Engine.Engine engine, MixGestureTarget target, TimeSpan pause)
    {
        _gesture = new(engine, target);
        _pauseMs = (long)pause.TotalMilliseconds;
    }

    public MixMovement(IAudioEngine engine, MixTarget target, TimeSpan pause)
    {
        _gesture = new(engine, target);
        _pauseMs = (long)pause.TotalMilliseconds;
    }

    public bool IsOpen => _gesture.IsOpen;

    public void Touch(Action set, long nowMs)
    {
        _gesture.Begin();
        set();
        _lastMs = nowMs;
    }

    public void Poll(long nowMs)
    {
        if (_gesture.IsOpen && nowMs - _lastMs >= _pauseMs) _gesture.End();
    }

    public void End() => _gesture.End();
}
