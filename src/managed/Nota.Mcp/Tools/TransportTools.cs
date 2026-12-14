// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP transport and tempo controls, marshalled to the authoring thread.

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class TransportTools(Transport transport, Recorder recorder, Mixer mixer, EditHistory history, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    private readonly Transport _transport = transport;
    private readonly Recorder _recorder = recorder;
    private readonly Mixer _mixer = mixer;

    public sealed record TransportState(bool Playing, double PositionBeats, double Bpm, bool LoopEnabled, double LoopStart, double LoopEnd,
                                        bool LoopRecordReplace);

    [McpServerTool(Name = "get_transport"), ToolSafety(Safety.Read), Description("Current transport state: playing, playhead position (beats), tempo (BPM), loop region, and loop record mode (LoopRecordReplace: false = overdub, true = replace).")]
    public Task<TransportState> GetTransport()
        => Read(() => new TransportState(_transport.IsPlaying, _transport.PositionBeats, _transport.Bpm, _transport.LoopEnabled, _transport.LoopStart, _transport.LoopEnd, _transport.LoopRecordingMode == LoopRecordingMode.Replace));

    [McpServerTool(Name = "play"), ToolSafety(Safety.Change), Description("Start playback from the current playhead position.")]
    public Task Play() => Mutate(_transport.Play);

    [McpServerTool(Name = "stop"), ToolSafety(Safety.Change), Description("Stop playback (a second stop returns the playhead to the start).")]
    public Task StopTransport() => Mutate(_transport.Stop);

    public sealed record RetryTakeOutcome(string Result);

    [McpServerTool(Name = "retry_take"), ToolSafety(Safety.Change), Description("Discard the take being recorded and record it again, leaving no undo step: an Arrangement take restarts from where the transport was started (counting in again if it did); a Session slot take records again into the same slot from the next launch quantum while other clips keep playing. Result: none (nothing was recording), arrangement, session, or failed (discarded but recording could not restart).")]
    public Task<RetryTakeOutcome> RetryTake()
        => Mutate(() => new RetryTakeOutcome(_recorder.RetryTake() switch
        {
            TakeRetryResult.Arrangement => "arrangement",
            TakeRetryResult.Session => "session",
            TakeRetryResult.Failed => "failed",
            _ => "none",
        }));

    [McpServerTool(Name = "seek"), ToolSafety(Safety.Change), Description("Move the playhead to a beat position (0 = bar 1).")]
    public Task Seek([Description("Target position in beats")] double beat) => Mutate(() => _transport.Seek(Math.Max(0, beat)));

    [McpServerTool(Name = "set_tempo"), ToolSafety(Safety.Change), Description("Set the project tempo in beats per minute. Fails while the tempo is "
        + "automated (the master track's Tempo lane has points): edit that lane with set_automation_points instead.")]
    public Task SetTempo([Description("Tempo in BPM (e.g. 120)")] double bpm) => Mutate(() =>
    {
        if (_transport.IsTempoAutomated)
            throw new InvalidOperationException("Tempo is automated on the master track; edit its Tempo lane");
        _transport.SetBpm(Math.Clamp(bpm, 20, 300));
    });

    [McpServerTool(Name = "set_time_signature"), ToolSafety(Safety.Change), Description("Set the time signature, e.g. numerator=4 denominator=4.")]
    public Task SetTimeSignature([Description("Beats per bar")] int numerator, [Description("Beat unit (1,2,4,8,16)")] int denominator)
        => Mutate(() => _transport.SetTimeSignature(Math.Clamp(numerator, 1, 32), Math.Clamp(denominator, 1, 32)));

    [McpServerTool(Name = "set_loop"), ToolSafety(Safety.Change), Description("Enable/disable the loop region and set its start/end in beats.")]
    public Task SetLoop([Description("Loop on/off")] bool enabled, [Description("Loop start beat")] double startBeat, [Description("Loop end beat")] double endBeat)
        => Mutate(() => _transport.SetLoop(enabled, Math.Max(0, startBeat), Math.Max(startBeat, endBeat)));

    [McpServerTool(Name = "set_loop_record_mode"), ToolSafety(Safety.Change), Description("Loop record mode for MIDI recorded with the loop on: replace=false overdubs (every pass adds to the take), replace=true keeps only the latest pass you play on. Applies from the next pass; an app preference.")]
    public Task SetLoopRecordMode([Description("true = replace, false = overdub")] bool replace) => Mutate(() => _transport.SetLoopRecordingMode(replace ? LoopRecordingMode.Replace : LoopRecordingMode.Overdub));

    [McpServerTool(Name = "set_metronome"), ToolSafety(Safety.Change), Description("Turn the metronome click on or off.")]
    public Task SetMetronome([Description("Metronome on/off")] bool enabled) => Mutate(() => _transport.SetMetronome(enabled));

    [McpServerTool(Name = "set_master_volume"), ToolSafety(Safety.Change), Description("Set the master output volume (0..1 linear).")]
    public Task SetMasterVolume([Description("Linear gain 0..1")] float volume) => Mutate(() => _mixer.SetMasterVolume(Math.Clamp(volume, 0f, 1f)));

    [McpServerTool(Name = "set_master_pan"), ToolSafety(Safety.Change), Description("Set the master pan (−1 left .. 0 centre .. 1 right), applied after the master devices, before the master fader.")]
    public Task SetMasterPan([Description("Pan −1..1")] float pan) => Mutate(() => _mixer.SetMasterPan(Math.Clamp(pan, -1f, 1f)));
}
