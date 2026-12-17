// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — mixer read/routing detail: return-bus sends, live level meters (per track + master),
// and a track's record-input source and hardware input (any input of the device, specs/086). Adding return buses and setting send levels live in TrackTools
// (add_return_track / set_send); this group adds the reads + the record-input source.

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class MixerTools(TrackCollection tracks, Mixer mixer, AudioIo audio, MidiIo midi, EditHistory history,
    IEngineDispatch dispatch, IArrangementRefresh refresh)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    public sealed record MeterLevels(float PeakL, float PeakR, float RmsL, float RmsR);
    public sealed record ReturnInfo(int Id, string Name, int Bus);

    [McpServerTool(Name = "get_send"), ToolSafety(Safety.Read), Description("Read a track's post-fader send level (0..1) to a return bus (0-based).")]
    public Task<float> GetSend(int trackId, int bus) => Read(() => tracks.FindById(trackId)?.GetSend(bus) ?? 0f);

    [McpServerTool(Name = "list_returns"), ToolSafety(Safety.Read), Description("List the return (aux/FX) buses: track id, name, and bus index for use with set_send/get_send.")]
    public Task<ReturnInfo[]> ListReturns() => Read(() =>
    {
        int n = tracks.Count;
        var list = new List<ReturnInfo>();
        for (int i = 0; i < n; i++)
        {
            if (tracks.At(i) is not { } track || !track.TryGetSnapshot(out var ti) || ti.Kind != TrackKind.Return) continue;
            list.Add(new ReturnInfo(ti.Id, track.Name, tracks.GetReturnIndex(ti.Id)));
        }
        return list.ToArray();
    });

    [McpServerTool(Name = "get_track_meter"), ToolSafety(Safety.Read), Description("Read a track's live output meter (linear 0..1 peak + RMS, per channel). Snapshot at call time.")]
    public Task<MeterLevels> GetTrackMeter(int trackId) => Read(() =>
        mixer.TryReadTrackMeter(trackId, out var m) ? new MeterLevels(m.PeakLeft, m.PeakRight, m.RmsLeft, m.RmsRight) : new MeterLevels(0, 0, 0, 0));

    [McpServerTool(Name = "get_master_meter"), ToolSafety(Safety.Read), Description("Read the master output meter (linear 0..1 peak + RMS, per channel). Snapshot at call time.")]
    public Task<MeterLevels> GetMasterMeter() => Read(() =>
    {
        var m = mixer.ReadMasterMeter();
        return new MeterLevels(m.PeakLeft, m.PeakRight, m.RmsLeft, m.RmsRight);
    });

    [McpServerTool(Name = "set_record_input"), ToolSafety(Safety.Change), Description("Set a track's record-input source (engine input-source index; 0 = none/default).")]
    public Task SetRecordInput(int trackId, int source) => Mutate(() => { if (tracks.FindById(trackId) is { } track) track.RecordInputSource = source; });

    [McpServerTool(Name = "get_record_input"), ToolSafety(Safety.Read), Description("Read a track's record-input source index.")]
    public Task<int> GetRecordInput(int trackId) => Read(() => tracks.FindById(trackId)?.RecordInputSource ?? 0);

    [McpServerTool(Name = "set_input_channels"), ToolSafety(Safety.Change), Description("Set an audio track's hardware input among the first two inputs: 0 = both as a stereo pair (1/2), 1 = input 1 alone, 2 = input 2 alone (a mono source, placed in the middle). For any input of a multi-input device use set_track_input.")]
    public Task SetInputChannels(int trackId, int channels) => Mutate(() => { if (tracks.FindById(trackId) is { } track) track.InputChannels = channels; });

    [McpServerTool(Name = "get_input_channels"), ToolSafety(Safety.Read), Description("Read an audio track's hardware input as 0 stereo pair (1/2), 1 input 1, 2 input 2 — or -1 for any other input (read it with get_track_input).")]
    public Task<int> GetInputChannels(int trackId) => Read(() =>
    {
        if (tracks.FindById(trackId) is not { } track) return -1;
        var (first, width) = track.GetInput();
        return new InputPick(first, width).AsChannels is { } c ? (int)c : -1;
    });

    public sealed record AudioInputInfo(int Index, string Name);
    public sealed record TrackInputInfo(int First, int Width, bool Available);

    [McpServerTool(Name = "list_audio_inputs"), ToolSafety(Safety.Read), Description("List the capture device's inputs (1-based index and the name the device gives it, \"\" if none). Opens the selected input device briefly if it isn't open yet.")]
    public Task<AudioInputInfo[]> ListAudioInputs() => Read(() =>
    {
        int n = audio.InputChannelCount;
        if (n <= 0) n = audio.ProbeInput();
        var list = new AudioInputInfo[Math.Max(n, 0)];
        for (int i = 0; i < list.Length; i++) list[i] = new(i + 1, audio.GetInputChannelName(i));
        return list;
    });

    [McpServerTool(Name = "set_track_input"), ToolSafety(Safety.Change), Description("Set an audio track's hardware input: input `first` (1-based) alone with width 1 — a mono source, recorded and heard in the middle — or the stereo pair first/first+1 with width 2 (first must be odd: 1, 3, 5…). The track's record input must be the hardware input (set_record_input 0) for it to take effect.")]
    public Task SetTrackInput(int trackId, int first, int width) => Mutate(() =>
    {
        var pick = new InputPick(first - 1, width);
        if (!pick.IsValid || tracks.FindById(trackId) is not { } track || !track.SetInput(pick.First, pick.Width))
            throw new ArgumentException($"input {first} width {width} is not a valid pick for track {trackId}: width 1 or 2, a stereo pair starts on an odd input, inputs 1..{InputPick.MaxChannels}, audio tracks only");
    });

    [McpServerTool(Name = "get_track_input"), ToolSafety(Safety.Read), Description("Read an audio track's hardware input: first input (1-based), width (1 mono, 2 stereo pair) and whether the current input device has it.")]
    public Task<TrackInputInfo> GetTrackInput(int trackId) => Read(() =>
    {
        if (tracks.FindById(trackId) is not { } track) return new TrackInputInfo(1, 2, false);
        var (first, width) = track.GetInput();
        return new TrackInputInfo(first + 1, width, track.IsInputAvailable);
    });

    public sealed record MidiInputPort(
        [property: Description("The input's uid (from list_midi_devices)")] string Uid,
        [property: Description("Channels 1-16 it plays on, at least one, in any order")] int[] Channels);

    public sealed record MidiInputPortInfo(string Uid, string? Name, int[] Channels,
        [property: Description("available, missing (not connected), over-limit (past Nota's 16 inputs) or ambiguous (listed twice)")] string Availability);

    public sealed record TrackMidiInputInfo(
        [property: Description("Device uid of its first port (null = All inputs)")] string? Uid,
        [property: Description("Channel of its first port, 0 = all")] int Channel,
        [property: Description("Whether that device is connected")] bool Connected,
        [property: Description("Every port the track listens to with its channels (empty = All inputs)")] MidiInputPortInfo[] Inputs);

    [McpServerTool(Name = "set_track_midi_input"), ToolSafety(Safety.Change), Description("Set which live MIDI reaches an instrument track when it is armed, and so what it records. Either a MIDI input device by uid (from list_midi_devices; omit or null for All inputs — every device plus the computer keyboard, gamepad and Nota Remote) and a channel (0 = all, 1-16); or `inputs`: a list of ports, each with its own channels (any of 1-16, not necessarily contiguous) — [] = All inputs. A device that is not connected is kept and receives nothing until it is. Notes held from an input the change leaves out end at once.")]
    public Task SetTrackMidiInput(int trackId, string? uid = null, int channel = 0, MidiInputPort[]? inputs = null) => Mutate(() =>
    {
        var track = tracks.FindById(trackId);
        if (inputs is not null)
        {
            if (uid is not null || channel != 0) throw new ArgumentException("give either uid + channel or inputs, not both");
            var ports = midi.GetPorts();
            var routes = new List<TrackMidiRoute>();
            foreach (var p in inputs)
            {
                if (string.IsNullOrEmpty(p.Uid)) throw new ArgumentException("every input needs a uid");
                if (p.Channels is not { Length: > 0 } || p.Channels.Any(c => c is < 1 or > 16))
                    throw new ArgumentException($"input {p.Uid}: channels must be 1-16, at least one");
                string name = ports.FirstOrDefault(x => x.Uid == p.Uid).Name ?? "";
                routes.Add(new TrackMidiRoute(p.Uid, TrackMidiRoute.Mask(p.Channels), name));
            }
            if (track is null || !track.SetMidiInputs(routes.Count == 0, TrackMidiRoute.AllChannels, routes))
                throw new ArgumentException($"track {trackId} is not an instrument track");
            return;
        }
        if (channel < 0 || channel > 16) throw new ArgumentException($"channel {channel}: 0 (all) or 1-16");
        if (track is null || !track.SetMidiInput(uid, channel))
            throw new ArgumentException($"track {trackId} is not an instrument track");
    });

    [McpServerTool(Name = "get_track_midi_input"), ToolSafety(Safety.Read), Description("Read an instrument track's MIDI input: its first device's uid (null = All inputs), channel (0 = all) and whether that device is connected, plus every port it listens to with its channels and availability.")]
    public Task<TrackMidiInputInfo> GetTrackMidiInput(int trackId) => Read(() =>
    {
        if (tracks.FindById(trackId) is not { } track) return new TrackMidiInputInfo(null, 0, true, []);
        var first = track.GetMidiInput();
        var (allInputs, _, routes) = track.GetMidiInputs();
        var ports = midi.GetPorts();
        var inputs = allInputs ? Array.Empty<MidiInputPortInfo>() : routes.Select(r =>
        {
            var a = Nota.Application.Midi.MidiRouteResolver.ResolveInput(ports, r.Uid);
            string avail = a switch
            {
                Nota.Application.Midi.RouteAvailability.Available => "available",
                Nota.Application.Midi.RouteAvailability.OverLimit => "over-limit",
                Nota.Application.Midi.RouteAvailability.Ambiguous => "ambiguous",
                _ => "missing",
            };
            string? name = ports.FirstOrDefault(p => p.Uid == r.Uid).Name is { Length: > 0 } portName ? portName
                : (r.Name.Length > 0 ? r.Name : null);
            var channels = Enumerable.Range(1, 16).Where(c => ((r.Channels >> (c - 1)) & 1) != 0).ToArray();
            return new MidiInputPortInfo(r.Uid, name, channels, avail);
        }).ToArray();
        return new TrackMidiInputInfo(first.Uid, first.Channel, first.Connected, inputs);
    });

    [McpServerTool(Name = "set_track_monitor"), ToolSafety(Safety.Change), Description("Turn live input monitoring on/off for an audio track: it plays its record-input source (hardware input, or another track's / return's output) through its devices and fader in real time, in place of its clips.")]
    public Task SetTrackMonitor(int trackId, bool on) => Mutate(() => { if (tracks.FindById(trackId) is { } track) track.Monitor = on; });

    [McpServerTool(Name = "get_track_monitor"), ToolSafety(Safety.Read), Description("Read whether an audio track is monitoring its record input live.")]
    public Task<bool> GetTrackMonitor(int trackId) => Read(() => tracks.FindById(trackId)?.Monitor ?? false);
}
