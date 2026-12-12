// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A user tool driven by a hardware control (specs/127 T039, research R8). A button runs it once
// with its defaults. A moving control (a CC, an axis) sends values far faster than a run takes:
// queue each tool once, keeping its latest value. The engine has one undo stack. Only one
// movement may own a group, so switching controls finishes the previous movement before
// starting another. A failed movement cancels its group without affecting another control.

namespace Nota.Scripting.Tools;

public sealed class ControlRuns
{
    private sealed class State
    {
        public double Value;
        public bool HasValue, Queued, Button;
        public long LastMs;
    }

    private readonly Func<Guid, double?, Task<bool>> _run;
    private readonly Action<Action> _post;
    private readonly Action _beginGroup, _endGroup, _cancelGroup;
    private readonly long _pauseMs;
    private readonly Dictionary<Guid, State> _tools = new();
    private readonly Queue<Guid> _queue = new();
    private State? _movement;
    private bool _scheduled, _stopping;
    private TaskCompletionSource? _draining;

    /// <param name="run">Runs the tool (null = defaults, else the first number parameter, 0..1); true when it went well.</param>
    /// <param name="post">Schedules work for the next UI frame.</param>
    public ControlRuns(Func<Guid, double?, Task<bool>> run, Action<Action> post, Action beginGroup, Action endGroup, TimeSpan pause, Action cancelGroup)
    {
        _run = run;
        _post = post;
        _beginGroup = beginGroup;
        _endGroup = endGroup;
        _cancelGroup = cancelGroup;
        _pauseMs = (long)pause.TotalMilliseconds;
    }

    /// <summary>Runs started so far (for tests and the status line).</summary>
    public int Runs { get; private set; }

    /// <summary>A movement holds an undo group open.</summary>
    public bool Moving => _movement is not null;

    /// <summary>A control's value for a tool: null for a button press, else 0..1.</summary>
    public void Push(Guid id, double? value, long nowMs)
    {
        if (_stopping) return;
        if (!_tools.TryGetValue(id, out var s)) _tools[id] = s = new State();
        if (value is null) s.Button = true;
        else
        {
            s.Value = Math.Clamp(value.Value, 0, 1);
            s.HasValue = true;
            s.LastMs = nowMs;
        }
        Enqueue(id, s);
        if (_scheduled || _draining is not null) return;
        _scheduled = true;
        _post(() => _ = DrainAsync());
    }

    private void Enqueue(Guid id, State s)
    {
        if (s.Queued) return;
        s.Queued = true;
        _queue.Enqueue(id);
    }

    public void Poll(long nowMs)
    {
        if (_movement is { } s && _draining is null && !s.Queued && nowMs - s.LastMs >= _pauseMs) Close();
    }

    // Stop the host first. Wait for the UI continuation that commits or cancels the movement
    // before another project can reuse the engine.
    public async Task FinishAsync()
    {
        _stopping = true;
        _queue.Clear();
        if (_draining is { } active) await active.Task;
        Close();
        _tools.Clear();
        _stopping = false;
    }

    private async Task DrainAsync()
    {
        _scheduled = false;
        if (_stopping || _draining is not null) return;
        var done = _draining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            while (_queue.TryDequeue(out var id))
            {
                var s = _tools[id];
                s.Queued = false;
                if (!s.Button && !s.HasValue) continue;
                if (s.Button || _movement != s) Close();
                double? v = null;
                if (s.Button)
                {
                    s.Button = false;
                    if (s.HasValue) Enqueue(id, s);
                }
                else
                {
                    v = s.Value;
                    s.HasValue = false;
                    if (_movement is null) { _beginGroup(); _movement = s; }
                }
                Runs++;
                bool ok;
                try { ok = await _run(id, v); }
                catch (Exception) { ok = false; }
                if (!ok)
                {
                    s.HasValue = s.Button = false;
                    if (_movement == s) { _movement = null; _cancelGroup(); }
                }
            }
        }
        finally { _draining = null; done.SetResult(); }
    }

    private void Close()
    {
        if (_movement is null) return;
        _movement = null;
        _endGroup();
    }
}
