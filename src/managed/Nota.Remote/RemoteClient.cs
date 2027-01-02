// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One connected phone. Its socket is read on a Kestrel thread: notes go straight to the engine
// from there (the engine's track-note entry is thread-safe), so a pad hit never waits for the UI
// tick; everything else is queued for the hub's UI-thread tick. Outgoing messages go through a
// channel drained by a single send loop, because a WebSocket allows one sender at a time.

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

using Nota.Application.Controllers;
namespace Nota.Remote;

/// <summary>A finger on a knob, and the parameter it started on (null: none, the knob is empty or mapped).</summary>
internal sealed class KnobTouch
{
    public ControlParam? Param;
    public string Device = "";
    /// <summary>It started on a page the phone no longer showed: it drives nothing.</summary>
    public bool Stale;
    /// <summary>It has taken its undo step (a pad's knob, specs/163).</summary>
    public bool Begun;
}

public sealed class RemoteClient
{
    private static int _nextId;

    private readonly WebSocket _ws;
    private readonly Channel<byte[]> _out = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private readonly object _notesGate = new();
    private readonly Dictionary<int, int> _held = new();   // pitch → track it started on

    public int ConnectionId { get; } = Interlocked.Increment(ref _nextId);
    public string Address { get; }
    public DateTime ConnectedAt { get; } = DateTime.UtcNow;

    /// <summary>The trusted device behind this connection (null until it says hello or pairs).</summary>
    public TrustedDevice? Device { get; internal set; }
    public string Name { get; internal set; } = "Phone";
    public string Model { get; internal set; } = "";

    /// <summary>The track this phone plays (0 = none yet). Read on the socket thread for notes.</summary>
    public volatile int TrackId;
    /// <summary>Where the track sat in the list, so a deleted track hands over to its neighbour.</summary>
    public int LastTrackIndex;
    /// <summary>The track follows Nota's selection.</summary>
    public volatile bool Follow;
    /// <summary>The screen the phone shows: what state it needs pushed.</summary>
    public volatile string Screen = "";
    /// <summary>The Macros screen's device (index into the track's chain as the phone lists it, the
    /// track itself first). −1: the one the track opens on (specs/163).</summary>
    public int MacroDevice = -1;
    /// <summary>The Macros screen's page of that device (specs/114).</summary>
    public int MacroPage;
    /// <summary>Macros follows the hardware controller — its track, device and page — and the
    /// phone's Track / Device / Page buttons move the controller (specs/114). On unless the phone
    /// turns it off.</summary>
    public volatile bool FollowController = true;
    /// <summary>The touch on each of the eight knobs, null for a knob nobody holds: every finger is
    /// its own (specs/167).</summary>
    internal readonly KnobTouch?[] Knobs = new KnobTouch?[8];
    /// <summary>The XY pad's touch has taken its undo step.</summary>
    internal bool XyBegun;
    /// <summary>Pitch, modulation and sustain as this phone plays them (specs/167).</summary>
    internal RemoteWheels Wheels { get; }
    /// <summary>The phone walks devices and pages itself (`mac.pg` / `pgs`, `nav`); an older client
    /// gets the flat list of "Device · 1/3" entries it picks with `sub` (specs/114).</summary>
    public bool PagedMacros;
    /// <summary>Which Drum Rack pad this phone shows: a knob held on another one doesn't stop it (specs/163).</summary>
    internal PadFocus? Pads;
    /// <summary>The last LED frame sent (RLE4 bytes) and what it showed; null off Macros (specs/114).</summary>
    internal byte[]? SentLed;
    internal string? SentLedKey;
    /// <summary>Round-trip time the phone measured, ms (−1 = not yet).</summary>
    public volatile int RttMs = -1;
    public long LastActivityTicks;

    // What this phone was last sent, so a tick only sends what changed.
    internal string? SentTheme;
    internal string? SentProject;
    internal string? SentFocus;      // the last controller focus (specs/107)
    internal bool FollowedMacro;     // the controller moved Macros while another screen showed (specs/107)
    internal string? SentWho;
    internal string? SentTransport;
    internal string? SentLit;
    internal string? SentLearn;
    internal string? SentScreenState;
    /// <summary>Clip previews this phone has, by slot, while it shows Scenes (#557); null off Scenes.</summary>
    internal Dictionary<int, ulong>? SentClips;

    public bool Authenticated => Device is not null;

    internal RemoteClient(WebSocket ws, string address, RemoteWheels wheels)
    {
        _ws = ws;
        Address = address;
        Wheels = wheels;
    }

    /// <summary>Queue a message. Dropped when the phone has stopped reading (a stale socket).</summary>
    public void Send(byte[] utf8Json)
    {
        if (_ws.State == WebSocketState.Open) _out.Writer.TryWrite(utf8Json);
    }

    public void Send(string json) => Send(Encoding.UTF8.GetBytes(json));

    /// <summary>Messages waiting to go out — the hub skips a phone's state tick while it lags.</summary>
    public int Backlog => _out.Reader.CanCount ? _out.Reader.Count : 0;

    /// <summary>Start the single send loop (once, when the socket opens).</summary>
    internal Task StartSendLoop(CancellationToken ct) => _sendLoop = SendLoopAsync(ct);

    private Task _sendLoop = Task.CompletedTask;
    /// <summary>How long a close waits for queued messages to go out first.</summary>
    private static readonly TimeSpan SendDrain = TimeSpan.FromSeconds(1);

    private async Task SendLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var msg in _out.Reader.ReadAllAsync(ct))
            {
                if (_ws.State != WebSocketState.Open) break;
                await _ws.SendAsync(msg, WebSocketMessageType.Text, true, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
    }

    internal void CompleteSend() => _out.Writer.TryComplete();

    /// <summary>Reads whole text messages until the socket closes.</summary>
    internal async Task ReceiveLoopAsync(Func<RemoteClient, JsonElement, Task> onMessage, CancellationToken ct)
    {
        var buf = new byte[16 * 1024];
        try
        {
            while (_ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                int len = 0;
                WebSocketReceiveResult r;
                do
                {
                    if (len == buf.Length) { await CloseAsync(WebSocketCloseStatus.MessageTooBig, "too big"); return; }
                    r = await _ws.ReceiveAsync(new ArraySegment<byte>(buf, len, buf.Length - len), ct);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    len += r.Count;
                } while (!r.EndOfMessage);
                if (r.MessageType != WebSocketMessageType.Text) continue;

                JsonDocument doc;
                try { doc = JsonDocument.Parse(buf.AsMemory(0, len)); }
                catch (JsonException) { continue; }
                using (doc)
                {
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        await onMessage(this, doc.RootElement);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
    }

    public async Task CloseAsync(WebSocketCloseStatus status, string reason)
    {
        CompleteSend();
        // Let what was queued go out first: a "kicked" or "denied" sent just before the close
        // is what tells the phone not to reconnect on its own. A phone that stopped reading
        // gets the close after a second anyway.
        await Task.WhenAny(_sendLoop, Task.Delay(SendDrain));
        try
        {
            if (_ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await _ws.CloseOutputAsync(status, reason, CancellationToken.None);
        }
        catch { /* already gone */ }
    }

    // ---- held notes ---------------------------------------------------------
    // A note-off goes to the track its note-on went to, so switching tracks (or another phone
    // deleting the track) mid-hold never hangs a note.

    /// <summary>Remember a note-on to <paramref name="track"/>. Returns the track of the same
    /// pitch's earlier note if it was still held (a retrigger), which must end first.</summary>
    internal int? NoteOn(int pitch, int track)
    {
        lock (_notesGate)
        {
            int? prev = _held.Remove(pitch, out int p) ? p : null;
            _held[pitch] = track;
            return prev;
        }
    }

    /// <summary>The track a held note started on (false when the phone doesn't hold it).</summary>
    internal bool TrackOf(int pitch, out int track)
    {
        lock (_notesGate) return _held.TryGetValue(pitch, out track);
    }

    internal bool NoteOff(int pitch, out int track)
    {
        lock (_notesGate) return _held.Remove(pitch, out track);
    }

    /// <summary>Drop every note the phone no longer claims in its ping (the "h" array) and
    /// return them for release. A late <c>off</c> that is still in flight is harmless: it
    /// arrives before the ping did (one socket, in order) or finds nothing held.</summary>
    internal List<(int Track, int Pitch)> UnclaimHeld(JsonElement claimed)
    {
        var keep = new HashSet<int>();
        foreach (var v in claimed.EnumerateArray())
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int p) && p is >= 0 and <= 127)
                keep.Add(p);
        lock (_notesGate)
        {
            var gone = _held.Where(kv => !keep.Contains(kv.Key))
                .Select(kv => (kv.Value, kv.Key)).ToList();
            foreach (var (_, pitch) in gone) _held.Remove(pitch);
            return gone;
        }
    }

    /// <summary>Every note still held (the link dropped, or the phone left): release them.</summary>
    internal List<(int track, int pitch)> TakeAllHeld()
    {
        lock (_notesGate)
        {
            var list = _held.Select(kv => (kv.Value, kv.Key)).ToList();
            _held.Clear();
            return list;
        }
    }

    internal int[] HeldPitches()
    {
        lock (_notesGate) return _held.Keys.ToArray();
    }
}
