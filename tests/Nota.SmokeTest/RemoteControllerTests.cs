// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using Nota.Engine;
using Nota.Application.Remote;
using Nota.Presentation.OnScreenController;
using Nota.Remote;

namespace Nota.SmokeTest;

/// <summary>Nota Remote's Controller screen (specs/167) over a real socket: several knobs held at once,
/// the wheels, and everything let go when the phone moves on or goes away.</summary>
internal static class RemoteControllerTests
{
    private const int Bend = PlayExpression.PitchWheel, Mod = PlayExpression.Modulation, Pedal = PlayExpression.Pedal;

    public static IEnumerable<(bool, string)> Run(Nota.Engine.Engine e, RemoteHub hub, RemotePairing pairing, int port)
    {
        var track = e.Tracks.AddInstrument();
        var other = e.Tracks.AddInstrument();
        var before = hub.Devices.Select(d => d.DeviceId).ToHashSet();
        using var phone = new Phone(port, hub);
        phone.Send(new { t = "pair", code = pairing.Code, name = "Controller", screen = "Mixer", pg = 1, fc = false });
        for (int i = 0; i < 100 && hub.Devices.Count == before.Count; i++) { hub.Tick(); Thread.Sleep(20); }
        for (int i = 0; i < 12; i++) hub.Tick();   // the track list is re-read every few ticks

        phone.Send(new { t = "track", id = track.Id });
        phone.Send(new { t = "sub", s = "Controller", i = 0, id = 0 });
        bool led = false;   // the display may come before the page
        var page = phone.Wait("mac", m => Id(m) == track.Id, also: m => led |= Is(m, "led") && Id(m) == track.Id);
        led = led || phone.Wait("led", m => Id(m) == track.Id) is not null;
        yield return (page is { } p && p.TryGetProperty("mod", out _) && led,
            "Controller gets the device page, its display and the modulation wheel");
        if (page is not { } shown) yield break;

        // Two knobs and a note at once; each finger is its own.
        int di = shown.GetProperty("di").GetInt32(), pg = shown.GetProperty("pg").GetInt32();
        double[] start = [Value(shown, 0), Value(shown, 1)];
        double[] to = [.. start.Select(v => v < 0.5 ? 0.9 : 0.1)];
        phone.Send(new { t = "on", p = 60, v = 0.8 });
        foreach (int i in new[] { 0, 1 }) phone.Send(new { t = "mac", i, v = start[i], ph = 1, id = track.Id, di, pg });
        foreach (int i in new[] { 0, 1 }) phone.Send(new { t = "mac", i, v = to[i], ph = 0 });
        var both = phone.Wait("mac", m => Near(Value(m, 0), to[0]) && Near(Value(m, 1), to[1]));
        phone.Send(new { t = "mac", i = 1, v = to[1], ph = 2 });
        phone.Send(new { t = "mac", i = 0, v = 0.5, ph = 0 });
        var first = phone.Wait("mac", m => Near(Value(m, 0), 0.5) && Near(Value(m, 1), to[1]));
        phone.Send(new { t = "mac", i = 0, v = 0.5, ph = 2 });
        phone.Settle();
        yield return (both is not null && first is not null, "two knobs held at once both turn, and one let go leaves the other in the hand");

        e.History.Undo();
        var one = phone.Wait("mac", m => Near(Value(m, 0), 0.5) != Near(Value(m, 1), to[1]));
        e.History.Undo();
        var none = phone.Wait("mac", m => Near(Value(m, 0), start[0]) && Near(Value(m, 1), start[1]));
        yield return (one is not null && none is not null, "each of the two knobs is its own undo step");

        // A Drum Rack's Pad page: Volume and Pan of one pad, both in the hand before either moves.
        var drums = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        drums.Rack.AddChain(6);
        drums.Rack.SetChainTriggerNote(0, 36);
        drums.Rack.SetChainGain(0, 0.5f);
        for (int i = 0; i < 12; i++) hub.Tick();
        phone.Send(new { t = "track", id = drums.Id });
        const int rack = 1;   // after the track itself (specs/163)
        phone.Send(new { t = "sub", s = "Controller", i = rack, pg = 0, id = drums.Id });
        var padPage = phone.Wait("mac", m => Id(m) == drums.Id && m.GetProperty("di").GetInt32() == rack && m.GetProperty("pg").GetInt32() == 0);
        e.History.Clear();
        float gain = drums.Rack.GetChainGain(0), pan = drums.Rack.GetChainPan(0);
        foreach (int i in new[] { 0, 1 })
            phone.Send(new { t = "mac", i, v = padPage is { } at ? Value(at, i) : 0, ph = 1, id = drums.Id, di = rack, pg = 0 });
        foreach (int i in new[] { 0, 1 }) phone.Send(new { t = "mac", i, v = 0.9, ph = 0 });
        phone.Until(() => drums.Rack.GetChainPan(0) > 0.5f);
        float loud = drums.Rack.GetChainGain(0), right = drums.Rack.GetChainPan(0);
        foreach (int i in new[] { 0, 1 }) { phone.Send(new { t = "mac", i, v = 0.9, ph = 2 }); phone.Settle(); }
        bool Pad(float g, float p) => Near(drums.Rack.GetChainGain(0), g) && Near(drums.Rack.GetChainPan(0), p);
        bool moved = padPage is not null && !Near(loud, gain) && !Near(right, pan) && Pad(loud, right);
        bool panBack = e.History.Undo() && Pad(loud, pan);
        bool gainBack = e.History.Undo() && Pad(gain, pan) && !e.History.CanUndo;
        yield return (moved && panBack && gainBack, $"two knobs of a pad held at once are an undo step each ({moved}, {panBack}, {gainBack})");
        phone.Send(new { t = "track", id = track.Id });
        phone.Wait("mac", m => Id(m) == track.Id);
        e.Tracks.Remove(drums);

        // Going to Macros keeps the page, and a move of a knob that was held there drives nothing.
        phone.Send(new { t = "mac", i = 0, v = start[0], ph = 1, id = track.Id, di, pg });
        phone.Send(new { t = "sub", s = "Macros", i = 99, id = track.Id });
        phone.Send(new { t = "mac", i = 0, v = to[0], ph = 0 });
        var macros = phone.Wait("mac", m => !m.TryGetProperty("mod", out _));
        phone.Settle();
        phone.Send(new { t = "sub", s = "Controller", i = 99, id = track.Id });
        var again = phone.Wait("mac", m => m.TryGetProperty("mod", out _));
        yield return (macros is { } mm && mm.GetProperty("di").GetInt32() == di && again is { } ag && ag.GetProperty("di").GetInt32() == di && Near(Value(ag, 0), start[0]),
            "Macros and Controller share the device and page; a knob held across the change is let go");

        // The wheels.
        void Wheel(string k, double v, int ph = 0, int? id = null) => phone.Send(new { t = "wheel", k, v, ph, id = id ?? track.Id });
        double Heard(int trackId, int controller)
        {
            e.RenderOffline(new float[512 * 2], 512, null);
            float v = e.Midi.GetDeliveredController(trackId, controller);
            return float.IsNaN(v) ? 0 : v;
        }
        bool Hears(int trackId, double bend, double mod, double pedal) => phone.Until(() =>
            Near(Heard(trackId, Bend), bend) && Near(Heard(trackId, Mod), mod) && Near(Heard(trackId, Pedal), pedal));

        Wheel("bend", 0.5, 1);
        Wheel("mod", 0.7, 1);
        Wheel("sus", 1, 1);
        bool played = Hears(track.Id, 0.5, 0.7, 1);
        Wheel("bend", 0, 2);
        Wheel("mod", 0.7, 2);
        bool let = Hears(track.Id, 0, 0.7, 1);
        var seen = phone.Wait("mac", m => m.TryGetProperty("mod", out var v) && Near(v.GetDouble(), 0.7));
        yield return (played && let && seen is not null, "pitch, modulation and sustain play the phone's track, and the phone is told the modulation");

        Wheel("bend", -0.5, 1);
        bool bent = Hears(track.Id, -0.5, 0.7, 1);
        phone.Send(new { t = "track", id = other.Id });
        bool rested = Hears(track.Id, 0, 0.7, 0);
        Wheel("bend", 1, 0);   // still for the track that was left
        phone.Settle();
        yield return (bent && rested && Hears(track.Id, 0, 0.7, 0) && Hears(other.Id, 0, 0, 0),
            "another track centres the bend and lifts sustain on the one that was left, and keeps its modulation");

        Wheel("bend", 1, 1, other.Id);
        Wheel("sus", 1, 1, other.Id);
        bool on = Hears(other.Id, 1, 0, 1);
        phone.Send(new { t = "sub", s = "Mixer" });
        yield return (on && Hears(other.Id, 0, 0, 0), "leaving the screen lets go of the wheels");

        phone.Send(new { t = "sub", s = "Controller", i = 0, id = other.Id });
        Wheel("bend", 1, 1, other.Id);
        Wheel("sus", 1, 1, other.Id);
        on = Hears(other.Id, 1, 0, 1);
        phone.Drop();
        yield return (on && Hears(other.Id, 0, 0, 0), "a phone that goes away leaves no bend and no sustain");

        foreach (var id in hub.Devices.Select(d => d.DeviceId).Where(id => !before.Contains(id)).ToList()) hub.Forget(id);
        e.Tracks.Remove(track);
        e.Tracks.Remove(other);
    }

    private static bool Is(JsonElement m, string type) => m.GetProperty("t").GetString() == type;
    private static int Id(JsonElement m) => m.GetProperty("id").GetInt32();
    private static double Value(JsonElement m, int knob) => m.GetProperty("k")[knob].TryGetProperty("v", out var v) ? v.GetDouble() : double.NaN;
    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.02;

    private sealed class Phone : IDisposable
    {
        private readonly ClientWebSocket _ws = new();
        private readonly ConcurrentQueue<JsonElement> _inbox = new();
        private readonly RemoteHub _hub;
        private readonly Task _reader;

        public Phone(int port, RemoteHub hub)
        {
            _hub = hub;
            _ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), CancellationToken.None).GetAwaiter().GetResult();
            _reader = Task.Run(ReadAsync);
        }

        public void Send(object message) =>
            _ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>Let Nota take what was sent, and forget what it has said so far.</summary>
        public void Settle()
        {
            for (int i = 0; i < 6; i++) { Thread.Sleep(20); _hub.Tick(); }
            _inbox.Clear();
        }

        public JsonElement? Wait(string type, Func<JsonElement, bool> where, Action<JsonElement>? also = null)
        {
            JsonElement? found = null;
            Until(() =>
            {
                while (found is null && _inbox.TryDequeue(out var m))
                {
                    also?.Invoke(m);
                    if (Is(m, type) && where(m)) found = m;
                }
                return found is not null;
            });
            return found;
        }

        public bool Until(Func<bool> done)
        {
            var until = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < until)
            {
                _hub.Tick();
                if (done()) return true;
                Thread.Sleep(15);
            }
            return false;
        }

        public void Drop() => _ws.Abort();

        private async Task ReadAsync()
        {
            var buffer = new byte[1 << 18];
            try
            {
                while (_ws.State == WebSocketState.Open)
                {
                    int length = 0;
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length - length), CancellationToken.None);
                        length += r.Count;
                    }
                    while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    _inbox.Enqueue(JsonDocument.Parse(buffer.AsMemory(0, length)).RootElement.Clone());
                }
            }
            catch (Exception) { /* the test dropped the link */ }
        }

        public void Dispose()
        {
            _ws.Abort();
            _reader.Wait(2000);
            _ws.Dispose();
        }
    }
}
