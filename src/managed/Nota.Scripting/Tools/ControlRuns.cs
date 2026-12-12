// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A user tool driven by a hardware control (specs/127 T039, research R8). A button runs it once
// with its defaults. A moving control (a CC, an axis) sends values far faster than a run takes:
// runs are coalesced, one in flight per tool and the latest value wins, scheduled at most once
// per UI frame; and the runs of one movement, ended by a pause, are one undo step (an undo group
// held open around them, as a fader's movement is one step). A run that fails inside a movement
// ends it: its own edits are reverted by the run as far as the run can (a nested group cannot
// be cancelled alone), the movement's earlier runs stay.

namespace Nota.Scripting.Tools;

public sealed class ControlRuns
{
    private sealed class State
    {
        public double Value;
        public bool HasValue, Busy, Scheduled, Open, Button;
        public long LastMs;
    }

    private readonly Func<Guid, double?, Task<bool>> _run;
    private readonly Action<Action> _post;
    private readonly Action _beginGroup, _endGroup, _cancelGroup;
    private readonly long _pauseMs;
    private readonly Dictionary<Guid, State> _tools = new();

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
    public bool Moving => _tools.Values.Any(s => s.Open);

    /// <summary>A control's value for a tool: null for a button press, else 0..1.</summary>
    public void Push(Guid id, double? value, long nowMs)
    {
        if (!_tools.TryGetValue(id, out var s)) _tools[id] = s = new State();
        if (value is null) s.Button = true;
        else
        {
            s.Value = Math.Clamp(value.Value, 0, 1);
            s.HasValue = true;
            s.LastMs = nowMs;
            if (!s.Open) { _beginGroup(); s.Open = true; }
        }
        if (s.Busy || s.Scheduled) return;
        s.Scheduled = true;
        _post(() => _ = DrainAsync(id, s));
    }

    /// <summary>Ends movements after their pause; call on a UI tick.</summary>
    public void Poll(long nowMs)
    {
        foreach (var s in _tools.Values)
            if (s.Open && !s.Busy && !s.Scheduled && !s.HasValue && nowMs - s.LastMs >= _pauseMs) Close(s);
    }

    private async Task DrainAsync(Guid id, State s)
    {
        s.Scheduled = false;
        while (s.Button || s.HasValue)
        {
            double? v = null;
            if (s.Button) s.Button = false;
            else { v = s.Value; s.HasValue = false; }
            s.Busy = true;
            Runs++;
            bool ok;
            try { ok = await _run(id, v); }
            catch (Exception) { ok = false; }
            s.Busy = false;
            if (!ok)
            {
                s.HasValue = false;
                if (s.Open) { s.Open = false; _cancelGroup(); }
                return;
            }
        }
    }

    private void Close(State s)
    {
        s.Open = false;
        _endGroup();
    }
}
