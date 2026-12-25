// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Threading;
using Nota.Engine;

namespace Nota.App;

/// <summary>A value dragged while automation is recorded writes its lane as it moves. The whole drag is one
/// undo group then, so Esc takes back what it wrote with the value. A take in progress keeps its own history
/// and is left alone.</summary>
internal sealed class DragHistory
{
    private readonly Engine.Engine _engine;
    private readonly Action _changed;
    private bool _open;

    private DragHistory(Engine.Engine engine, Action changed) => (_engine, _changed) = (engine, changed);

    /// <param name="changed">Runs after a drag was taken back: the engine's lanes are the ones from before it.</param>
    public static void Attach(WindowBindings bindings, Engine.Engine engine, Action changed)
    {
        var history = new DragHistory(engine, changed);
        bindings.Listen(history.Taken, h => ValueGrab.Taken += h, h => ValueGrab.Taken -= h);
        bindings.Listen<Action<bool>>(history.Ended, h => ValueGrab.Ended += h, h => ValueGrab.Ended -= h);
    }

    private void Taken()
    {
        _open = !_engine.IsDisposed && _engine.Automation.IsRecording && _engine.Transport.IsPlaying && !_engine.Recorder.IsRecording;
        if (_open) _engine.History.BeginGroup();
    }

    private void Ended(bool cancelled)
    {
        if (!_open || _engine.IsDisposed) return;
        _open = false;
        if (!cancelled) _engine.History.EndGroup();
        else if (_engine.History.CancelGroup()) Dispatcher.UIThread.Post(_changed);   // not under the control that is letting go
    }
}
