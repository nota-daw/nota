// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The run's time limit as a Jint constraint, paused while a catalogue operation runs so a script
// is charged only for its own statements (research R6), and the Stop button's cancellation.

using System.Diagnostics;
using Jint;

namespace Nota.Scripting.Runtime;

internal sealed class ScriptClock(TimeSpan limit, CancellationToken ct) : Constraint
{
    private readonly Stopwatch _watch = new();
    private int _paused;

    public TimeSpan Elapsed => _watch.Elapsed;

    public override void Check()
    {
        if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
        if (_watch.Elapsed > limit) throw new ScriptLimitException("time");
    }

    public override void Reset() => _watch.Restart();

    /// <summary>Stop charging time until the returned scope is disposed (nests).</summary>
    public Paused Pause()
    {
        if (_paused++ == 0) _watch.Stop();
        return new Paused(this);
    }

    public readonly struct Paused(ScriptClock clock) : IDisposable
    {
        public void Dispose()
        {
            if (--clock._paused == 0) clock._watch.Start();
        }
    }
}
