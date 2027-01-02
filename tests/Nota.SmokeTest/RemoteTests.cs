// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Remote: the engine's track-addressed notes (a phone plays its own track, armed or not,
// and never leaks into other tracks), pairing (codes rotate, wrong guesses lock out, tokens
// survive a restart, forgetting revokes), and a phone session over a real WebSocket against
// a running server — pair, receive the project, play a note, change the mixer, respect the
// play-only access level, release held notes when the phone drops.

using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nota.Application;
using Nota.Application.Articulations;
using Nota.Application.Controllers;
using Nota.Application.Displays;
using Nota.Infrastructure;
using Nota.Application.Remote;
using Nota.Remote;

namespace Nota.SmokeTest;

internal static class RemoteTests
{
    // Energy at one frequency (Goertzel) of interleaved stereo at 48 kHz, left channel.
    private static double Goertzel(float[] st, double hz)
    {
        double w = 2 * Math.PI * hz / 48000.0, c = 2 * Math.Cos(w), s1 = 0, s2 = 0;
        for (int i = 0; i < st.Length; i += 2) { double s0 = st[i] + c * s1 - s2; s2 = s1; s1 = s0; }
        return s1 * s1 + s2 * s2 - c * s1 * s2;
    }

    private static float Rms(float[] buf, int frames)
    {
        double sum = 0;
        for (int i = 0; i < frames * 2; i++) sum += buf[i] * (double)buf[i];
        return (float)Math.Sqrt(sum / (frames * 2));
    }

    // Render a few blocks and return the loudest.
    private static float Loudest(Nota.Engine.Engine e, int blocks = 8)
    {
        var b = new float[512 * 2];
        float max = 0;
        for (int i = 0; i < blocks; i++) { e.RenderOffline(b, 512, null); max = Math.Max(max, Rms(b, 512)); }
        return max;
    }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Engine()) yield return r;
        foreach (var r in Pairing()) yield return r;
        foreach (var r in Links()) yield return r;
        foreach (var r in RemoteServiceTests.Run()) yield return r;
        foreach (var r in Session()) yield return r;
    }

    // ---- USB links (the classifier is pure where it can be tested) --------------------------

    private static IEnumerable<(bool, string)> Links()
    {
        if (OperatingSystem.IsMacOS())
        {
            var ports = RemoteLinks.HardwarePorts();
            yield return (ports.Count > 0 && ports.Keys.All(d => d.Length > 0) && ports.Values.All(p => p.Length > 0),
                $"macOS hardware ports read in-process from SystemConfiguration ({string.Join(", ", ports.Select(kv => kv.Key + "=" + kv.Value))})");

            RemoteLinks.Invalidate();
            int before = RemoteLinks.PortReads, cleared = RemoteLinks.Invalidations;
            for (int i = 0; i < 20; i++) { RemoteLinks.All(); RemoteLinks.OnUsbLink(IPAddress.Parse("192.0.2.2")); }
            // A real network change mid-loop clears the map once more and earns one more read.
            int reads = RemoteLinks.PortReads - before, changes = RemoteLinks.Invalidations - cleared;
            yield return (reads >= 1 && reads <= 1 + changes,
                $"link queries reuse the port map until the network changes (read {reads}× for 40 queries, {changes} network change(s))");
        }

        yield return (RemoteLinks.InSubnet(IPAddress.Parse("192.0.2.2"), IPAddress.Parse("192.0.2.1"), 24),
            "a phone on the USB subnet is recognised (192.0.2.2 in 192.0.2.1/24)");
        yield return (!RemoteLinks.InSubnet(IPAddress.Parse("192.168.1.9"), IPAddress.Parse("192.0.2.1"), 24),
            "a Wi-Fi phone is not on the USB subnet");
        yield return (RemoteLinks.InSubnet(IPAddress.Parse("192.0.2.2"), IPAddress.Parse("192.0.2.1"), 30)
            && !RemoteLinks.InSubnet(IPAddress.Parse("192.0.2.4"), IPAddress.Parse("192.0.2.1"), 30),
            "the prefix length cuts where it should (/30 holds .1 and .2, not .4)");
        yield return (RemoteLinks.InSubnet(IPAddress.Parse("10.0.0.5"), IPAddress.Parse("10.0.0.1"), 0),
            "/0 contains everything");
        yield return (!RemoteLinks.InSubnet(IPAddress.Parse("::1"), IPAddress.Parse("10.0.0.1"), 24)
            && !RemoteLinks.InSubnet(IPAddress.Parse("10.0.0.5"), IPAddress.Parse("10.0.0.1"), 33),
            "nonsense prefixes and IPv6 match nothing");

        // The address in the link and QR (#85): the chosen interface while it is up, else the best.
        var links = new List<RemoteLink>
        {
            new("172.20.10.2", true, "USB", "en7"),
            new("192.168.1.20", false, "Wi-Fi", "en0"),
            new("192.168.1.21", false, "Wi-Fi", "en0"),
            new("10.0.0.5", false, "Ethernet", "en1"),
        };
        yield return (RemoteLinks.Pick(links, null)?.Address == "172.20.10.2" && RemoteLinks.Pick(links, "")?.Address == "172.20.10.2",
            "Automatic shows the best address (USB first)");
        yield return (RemoteLinks.Pick(links, "en1")?.Address == "10.0.0.5", "a chosen interface's address goes in the QR");
        yield return (RemoteLinks.Pick(links, "en0")?.Address == "192.168.1.20", "an interface with two addresses shows its first");
        yield return (RemoteLinks.Pick(links, "utun3")?.Address == "172.20.10.2", "a chosen interface that isn't up falls back to Automatic");
        yield return (RemoteLinks.Pick(new List<RemoteLink>(), "en0") is null, "no network, no address");
    }

    private static IEnumerable<(bool, string)> Engine()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        int a = e.Tracks.AddInstrument().Id;
        int b = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(b)?.SetMute(false);
        Loudest(e, 2);

        e.Midi.SendTrackNoteOn(a, 60, 0.9f);
        float on = Loudest(e);
        yield return (on > 0.005f, $"a track-addressed note plays its unarmed track (rms={on:F4})");
        e.Midi.SendTrackNoteOff(a, 60);
        Loudest(e, 40);
        float off = Loudest(e, 4);
        yield return (off < 1e-3f, $"its note-off releases it (rms={off:F5})");

        // The same note on the other track only, then mute that track: silence proves it went
        // nowhere else.
        e.Tracks.FindById(b)?.SetMute(true);
        e.Midi.SendTrackNoteOn(b, 64, 0.9f);
        float leak = Loudest(e);
        yield return (leak < 1e-4f, $"an addressed note plays only its own track (rms={leak:F5} with that track muted)");
        e.Midi.SendTrackNoteOff(b, 64);
        Loudest(e, 40);

        // A finger sliding across pads over Wi-Fi: on/off pairs arrive in one burst, inside one
        // audio block. Live events all sit at offset 0 there and offs sort ahead of ons, so
        // without care each note's off ran before its on and the notes rang forever.
        e.Tracks.FindById(b)?.SetMute(false);
        foreach (int p in new[] { 60, 62, 64, 65, 67 }) { e.Midi.SendTrackNoteOn(a, p, 0.9f); e.Midi.SendTrackNoteOff(a, p); }
        e.Midi.SendTrackNoteOn(a, 69, 0.9f); e.Midi.SendTrackNoteOff(a, 69); e.Midi.SendTrackNoteOn(a, 69, 0.9f); e.Midi.SendTrackNoteOff(a, 69);
        Loudest(e, 60);
        float burst = Loudest(e, 4);
        yield return (burst < 1e-3f, $"a burst of quick on/off pairs in one block leaves no note hanging (rms={burst:F5})");

        // Ordinary live input keeps its rule: nothing armed, nothing plays.
        e.Midi.NoteOn(67, 0.9f);
        float live = Loudest(e);
        yield return (live < 1e-4f, $"ordinary live notes still need an armed track (rms={live:F5})");
        e.Midi.NoteOff(67);

        // Recording: a phone note on the take's track is captured; on another track it is not.
        using var r = new Nota.Engine.Engine();
        r.Transport.SetBpm(120);
        int rec = r.Tracks.AddInstrument().Id;
        int other = r.Tracks.AddInstrument().Id;
        r.Tracks.FindById(rec)?.SetArmed(true);
        r.Recorder.Start();
        Loudest(r, 4);
        r.Midi.SendTrackNoteOn(rec, 60, 0.8f);
        r.Midi.SendTrackNoteOn(other, 72, 0.8f);
        Loudest(r, 20);
        r.Midi.SendTrackNoteOff(rec, 60);
        r.Midi.SendTrackNoteOff(other, 72);
        Loudest(r, 4);
        r.Recorder.Stop();
        r.Poll();
        var notes = new List<int>();
        if (r.Tracks.TryGetSnapshot(0, out var ti))
            for (int c = 0; c < ti.ClipCount; c++) notes.AddRange((r.Tracks.FindById(rec)?.Clips.GetNotes(c) ?? []).Select(n => n.Pitch));
        yield return (notes.Contains(60), "a phone note on the armed track is recorded into the take");
        yield return (!notes.Contains(72), "a phone note on another track is not recorded into it");
    }

    private static IEnumerable<(bool, string)> Pairing()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-remote-test-" + Guid.NewGuid().ToString("N"));
        string store = Path.Combine(dir, "trusted.json");
        var p = new RemotePairing(store);
        string code = p.Code;
        yield return (code.Length == 4 && code.All(char.IsDigit), "the code is four digits");

        var wrong = code == "0000" ? "0001" : "0000";
        yield return (p.Pair(wrong, "x", "1.2.3.4", out var err1) is null && err1 == "code", "a wrong code is refused");
        var ok = p.Pair(code, "Egor's iPhone", "1.2.3.4", out _);
        yield return (ok is not null && ok.Value.Device.Name == "Egor's iPhone", "the right code pairs and names the phone");
        yield return (p.Code != code, "the code changes after a pairing");
        yield return (p.Pair(code, "again", "1.2.3.5", out _) is null, "a used code can't pair a second phone");

        // Five wrong codes from one address lock it out, even for the right code.
        string sender = "10.0.0.9";
        string? last = null;
        for (int i = 0; i < 5; i++) p.Pair(p.Code == "1111" ? "2222" : "1111", "y", sender, out last);
        yield return (last == "locked" && p.Pair(p.Code, "y", sender, out var e2) is null && e2 == "locked", "five wrong codes lock the sender out");

        var token = ok!.Value.Token;
        var reload = new RemotePairing(store);
        yield return (reload.Authenticate(token)?.Name == "Egor's iPhone", "a token survives a restart");
        yield return (reload.Authenticate(token + "x") is null, "a wrong token is refused");
        yield return (!File.ReadAllText(store).Contains(token), "the token itself is never stored");
        reload.Forget(ok.Value.Device.Id);
        yield return (reload.Authenticate(token) is null, "a forgotten phone's token stops working");
        try { Directory.Delete(dir, true); } catch { }
    }

    private sealed class FakeHost : IRemoteHost
    {
        public string HostName => "Test Mac";
        // Two appearances the test switches between: Nota in a dark theme with a separate
        // light-mode pick, then Nota in its light pick (so one id serves two roles).
        public static readonly RemoteTheme Dark = Theme("test-dark", true, "#1E1F22"), Light = Theme("test-light", false, "#C9CBCF");
        public static readonly RemoteAppearance DarkOn = new(Dark, Dark, Light, "#17181A", "#FFFFFF");
        public static readonly RemoteAppearance LightOn = new(Light, Dark, Light, "#17181A", "#FFFFFF");
        // A user skin (spec 087) with its own typeface and square corners (specs/090).
        public static readonly RemoteTheme Skin = Theme("test-skin", true, "#101010") with
        {
            Font = "IBM Plex Sans",
            Radii = new Dictionary<string, double> { ["card"] = 0, ["group"] = 0, ["field"] = 0, ["cell"] = 0, ["valueBar"] = 0, ["switch"] = 0, ["fine"] = 0 },
        };
        public static readonly RemoteAppearance SkinOn = new(Skin, Dark, Light, "#17181A", "#FFFFFF");
        public RemoteAppearance Appearance { get; set; } = DarkOn;
        private static RemoteTheme Theme(string id, bool dark, string ground) =>
            new(id, id, dark, new Dictionary<string, string> { ["BgApp"] = ground, ["Accent"] = "#FF9F1C", ["ShadowBevel"] = "#FFFFFF12" });
        public string ArticulationColor(Articulation articulation) => $"#{(articulation.ColorArgb ?? 0xFF58B368) & 0xFFFFFF:X6}";
        public string TrackColor(int trackId) => "#58B368";
        public string ClipColor(int trackId, int scene) => "#4FA3E0";
        public int SelectedTrackId { get; set; }
        public (int Count, int Articulation, int Revision) Notes = (2, -1, 123);
        public (int Count, int Articulation, int Revision) SelectedNotes(int trackId) => Notes;
        public bool AssignArticulation(int trackId, int articulation)
        {
            Notes = Notes with { Articulation = articulation };
            return true;
        }
        public RemoteSessionSelection SessionSelection { get; set; }
        public bool SessionAcross { get; set; }
        public RemoteControllerFocus? ControllerFocus { get; set; }
        public int ProjectKeyCode => -1;
        public IReadOnlyList<(string Name, double StartBeat)> Sections => new[] { ("Intro", 0.0), ("Drop", 16.0) };
        public bool Recording { get; set; }
        public bool LoopOn { get; set; }
        public bool MetronomeOn { get; set; }
        public int Plays;
        public void Play() => Plays++;
        public void Stop() { }
        public void SetRecord(bool on) => Recording = on;
        public void SetLoop(bool on) => LoopOn = on;
        public void SetLoopRange(double s, double e) { }
        public void SetMetronome(bool on) => MetronomeOn = on;
        public void SetBpm(double bpm) { }
        public double MasterVolume { get; set; } = 1;
        public bool Undo() => false;
        public int Refreshes;
        public void Refresh() => Refreshes++;
        public bool LearnArmed => false;
        public string? LearnPendingName => null;
        public int PhoneControlCalls;   // specs/114: a stale touch must not reach MIDI Learn
        public PhoneControlResult PhoneControl(int controlId, int trackId, double norm) { PhoneControlCalls++; return PhoneControlResult.None; }
        public string? PhoneMappingName(int controlId, int trackId) => null;
        public void DevicesChanged() { }
        public void Activity() { }
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>The status line a raw request (no client-side path normalization) gets.</summary>
    private static int RawStatus(int port, string request)
    {
        try
        {
            using var c = new TcpClient("127.0.0.1", port);
            c.GetStream().Write(Encoding.UTF8.GetBytes(request));
            var buf = new byte[512];
            int n = c.GetStream().Read(buf, 0, buf.Length);
            var parts = Encoding.UTF8.GetString(buf, 0, n).Split(' ');
            return parts.Length > 1 && int.TryParse(parts[1], out int st) ? st : 0;
        }
        catch { return 0; }
    }

    /// <summary>A phone from before device pages: its flat list has no entry for the track itself, so its
    /// knobs must never be the track's under a device's name (specs/163).</summary>
    private static IEnumerable<(bool, string)> OlderPhone(Nota.Engine.Engine e, RemoteHub hub, RemotePairing pairing, int port)
    {
        var track = e.Tracks.AddAudio();
        int delay = track.Devices.AddAudioEffectIndex(DevicePageCatalog.Known.First(k => k.TypeKey == "builtin:fx:delay").Kind);
        track.Devices.AddAudioEffectIndex(DevicePageCatalog.Known.First(k => k.TypeKey == "builtin:fx:chorus").Kind);
        string name = track.Devices.GetAudioEffectName(delay);
        var before = hub.Devices.Select(d => d.DeviceId).ToHashSet();
        using var ws = new ClientWebSocket();
        ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), CancellationToken.None).GetAwaiter().GetResult();
        void Send(object m) => ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(m)), WebSocketMessageType.Text, true, CancellationToken.None).GetAwaiter().GetResult();
        var macros = new System.Collections.Concurrent.ConcurrentQueue<JsonElement>();
        var reader = Task.Run(async () =>
        {
            var buf = new byte[1 << 18];
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    int len = 0;
                    WebSocketReceiveResult r;
                    do { r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, len, buf.Length - len), CancellationToken.None); len += r.Count; } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    var m = JsonDocument.Parse(buf.AsMemory(0, len)).RootElement.Clone();
                    if (m.GetProperty("t").GetString() == "mac") macros.Enqueue(m);
                }
            }
            catch (Exception) { /* closed below */ }
        });
        JsonElement? Macros(Func<JsonElement, bool> where)
        {
            var until = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < until)
            {
                hub.Tick();
                while (macros.TryDequeue(out var m)) if (where(m)) return m;
                Thread.Sleep(20);
            }
            return null;
        }
        static string Entry(JsonElement m) => m.GetProperty("devs")[m.GetProperty("di").GetInt32()].GetString()!;
        static string Knob(JsonElement m) => m.GetProperty("k")[0].GetProperty("n").GetString()!;

        Send(new { t = "pair", code = pairing.Code, name = "Old phone", screen = "Mixer" });
        for (int i = 0; i < 100 && hub.Devices.Count == before.Count; i++) { hub.Tick(); Thread.Sleep(20); }
        for (int i = 0; i < 12; i++) hub.Tick();   // the track list is re-read every few ticks
        Send(new { t = "sub", s = "Macros", i = 0 });
        Send(new { t = "track", id = track.Id });
        var first = Macros(m => m.GetProperty("id").GetInt32() == track.Id);
        yield return (first is { } f && Entry(f).StartsWith(name, StringComparison.Ordinal) && Knob(f) != "Volume",
            $"an older phone opens an audio track on its first effect, with that effect's knobs ({(first is { } g ? Entry(g) + ": " + Knob(g) : "nothing")})");
        int last = first is { } l ? l.GetProperty("devs").GetArrayLength() - 1 : 0;
        Send(new { t = "sub", s = "Macros", i = last });
        var end = Macros(m => m.GetProperty("di").GetInt32() == last);
        Send(new { t = "sub", s = "Macros", i = 0 });
        var back = Macros(m => m.GetProperty("di").GetInt32() == 0);
        yield return (last > 0 && end is not null && back is { } b && Entry(b).StartsWith(name, StringComparison.Ordinal) && Knob(b) != "Volume",
            "an older phone picks the last entry of its list and the first again");

        foreach (var id in hub.Devices.Select(d => d.DeviceId).Where(id => !before.Contains(id)).ToList()) hub.Forget(id);
        try { ws.Abort(); } catch { }
        reader.Wait(2000);
        e.Tracks.Remove(track);
        hub.Tick();
    }

    /// <summary>Every built-in device page as a phone gets it: the frame draws, and a knob that
    /// moves puts its own name and value in the header. Needs a connected phone, which is what
    /// makes the hub list the tracks.</summary>
    private static IEnumerable<(bool, string)> EveryPageFrame(Nota.Engine.Engine e, RemoteHub hub, FakeHost host)
    {
        var known = DevicePageCatalog.Known.Where(k => !k.TypeKey.StartsWith("rack:", StringComparison.Ordinal)).ToList();
        var shown = new List<(string Key, Nota.Engine.Track Track, DeviceAddress Address)>();
        foreach (var (section, kind, key) in known)
        {
            var track = e.Tracks.AddInstrument();
            if (section == FocusSection.Instrument) track.Devices.TrySetBuiltinInstrument(kind);
            shown.Add((key, track, section switch
            {
                FocusSection.Instrument => DeviceAddress.Instrument(track.Id),
                FocusSection.Audio => new DeviceAddress(track.Id, FocusSection.Audio, track.Devices.AddAudioEffectIndex(kind)),
                _ => new DeviceAddress(track.Id, FocusSection.Midi, track.Devices.AddMidiEffect(kind)),
            }));
        }
        for (int i = 0; i < 12; i++) hub.Tick();   // the track list is re-read every few ticks

        // The on-screen controller's own session (specs/151, SC-005) beside the phone's. Some pages
        // move with the clock, so both get one that stands.
        var displays = typeof(RemoteHub).GetField("_displays", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        object live = displays.GetValue(hub)!;
        displays.SetValue(hub, new DisplaySession(e, () => 1000));
        var screen = new DisplaySession(e, () => 1000);
        // The surfaces walk the track itself and a Drum Rack's pads too (specs/163).
        var surface = new WalkSurface(e.Tracks.ReturnCount, screen.Pads);
        int compared = 0;
        var differ = new List<string>();
        foreach (var (key, track, address) in shown)
        {
            var devs = DeviceWalk.For(track, a => FocusedDevice.Build(e.Tracks, a, ((IRemoteHost)host).DevicePages), surface);
            int di = DeviceWalk.IndexOf(devs, address);
            for (int p = 0; di >= 0 && p < devs[di].Pages.Count; p++, compared++)
            {
                screen.NextTick();
                if (screen.Render(devs[di], p).Bytes is not { } own || !own.AsSpan().SequenceEqual(hub.RenderDisplay(track.Id, di, p)?.Rle4())) differ.Add($"{key} page {p + 1}");
            }
        }
        displays.SetValue(hub, live);
        yield return (differ.Count == 0 && compared > known.Count, $"the on-screen controller shows the phone's picture ({compared} pages){(differ.Count > 0 ? " — not: " + string.Join(", ", differ.Take(8)) : "")}");

        var missing = new List<string>();
        var wrong = new List<string>();
        int pages = 0, turned = 0;
        foreach (var (key, track, address) in shown)
        {
            var devs = DeviceWalk.For(track, a => FocusedDevice.Build(e.Tracks, a, ((IRemoteHost)host).DevicePages), surface);
            int di = DeviceWalk.IndexOf(devs, address);
            for (int p = 0; di >= 0 && p < devs[di].Pages.Count; p++)
            {
                string where = $"{key} page {p + 1}";
                if (hub.RenderDisplay(track.Id, di, p) is not { } still || still.Dots.All(d => d == 0)) { missing.Add(where); continue; }
                pages++;
                var knobs = devs[di].Pages[p].Knobs;
                double[] Values() => knobs.Select(k => k is null ? 0 : ControlParams.Get(track, k)).ToArray();
                var before = Values();
                int moved = -1;
                for (int k = 0; k < knobs.Count && moved < 0; k++)
                {
                    if (knobs[k] is not { } param) continue;
                    ControlParams.Set(e.Automation, track, param, before[k] < 0.5 ? 0.95 : 0.05);
                    var after = Values();
                    // A knob can move others with it (a mode, a link): the header names the last.
                    for (int j = after.Length - 1; j >= 0; j--) if (Math.Abs(after[j] - before[j]) > 0.0015) { moved = j; break; }
                }
                if (moved < 0) continue;
                var name = knobs[moved]!;
                var want = new LedFrame();
                DisplayRenderer.Header(want, "", "", "", DisplayRenderer.Overlay(name.Name, ControlParams.Text(track, name, ControlParams.Get(track, name))));
                var got = hub.RenderDisplay(track.Id, di, p)!;
                turned++;
                int header = LedFrame.W * DisplayRenderer.HeaderRows;
                if (!got.Dots.AsSpan(0, header).SequenceEqual(want.Dots.AsSpan(0, header))) wrong.Add($"{where} ({name.Name})");
            }
            if (di < 0) missing.Add(key);
        }
        yield return (missing.Count == 0 && pages > known.Count, $"every built-in device page has a frame for the phone ({pages} pages){(missing.Count > 0 ? " — missing: " + string.Join(", ", missing.Take(8)) : "")}");
        yield return (wrong.Count == 0 && turned > pages / 2, $"a turned knob puts its name and value in the frame's header ({turned} pages){(wrong.Count > 0 ? " — wrong: " + string.Join(", ", wrong.Take(8)) : "")}");
    }

    private static IEnumerable<(bool, string)> Session()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        int inst = e.Tracks.AddInstrument().Id;
        var pairing = new RemotePairing(null);
        var access = RemoteAccess.Control;
        var host = new FakeHost();
        var hub = new RemoteHub(e, pairing) { Host = host, Access = () => access, HostName = "Test Mac" };
        var server = new RemoteServer();
        int port = FreePort();
        bool started = true;
        try { server.StartAsync(hub, port).GetAwaiter().GetResult(); }
        catch { started = false; }
        yield return (started, $"the server starts on port {port}");
        if (!started) yield break;

        var http = new HttpClient();
        string page = "";
        try { page = http.GetStringAsync($"http://127.0.0.1:{port}/").GetAwaiter().GetResult(); } catch { }
        yield return (page.Contains("id=\"app\"") && page.Contains("manifest.webmanifest"), "the built phone app is served at / (not the not-built placeholder)");

        // Every asset the page references must be served: a bare MapFallback matches only
        // dotless paths, so index.html's script would 404 and the page would stay empty.
        var assets = Regex.Matches(page, "(?:src|href)=\"\\.//?([^\"]+)\"").Select(m => "/" + m.Groups[1].Value.TrimStart('/')).Distinct().ToList();
        int served = 0;
        foreach (var a in assets)
            try { if ((int)http.GetAsync($"http://127.0.0.1:{port}{a}").GetAwaiter().GetResult().StatusCode == 200) served++; } catch { }
        yield return (assets.Count > 0 && served == assets.Count, $"every asset the page references is served ({served}/{assets.Count})");

        // HttpClient normalizes /../../etc/passwd to /etc/passwd, which must come back as the
        // app shell — nothing on the computer's disk is ever served. A literal ../ sent over a
        // raw socket (curl --path-as-is) is refused outright.
        string shell = "";
        try { shell = http.GetStringAsync($"http://127.0.0.1:{port}/../../etc/passwd").GetAwaiter().GetResult(); } catch { }
        yield return (shell.Contains("id=\"app\"") && !shell.Contains("root:"), "a path walk-out gets the app shell, never a file");
        yield return (RawStatus(port, "GET /../secrets.txt HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n") is 400 or 404,
            "a literal ../ over a raw socket is refused");

        var ws = new ClientWebSocket();
        ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), CancellationToken.None).GetAwaiter().GetResult();
        var inbox = new List<JsonElement>();
        var cts = new CancellationTokenSource();
        var reader = Task.Run(async () =>
        {
            var buf = new byte[1 << 16];
            while (ws.State == WebSocketState.Open && !cts.IsCancellationRequested)
            {
                int len = 0;
                WebSocketReceiveResult r;
                try
                {
                    do { r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, len, buf.Length - len), cts.Token); len += r.Count; }
                    while (!r.EndOfMessage);
                }
                catch { break; }
                if (r.MessageType == WebSocketMessageType.Close) break;
                var doc = JsonDocument.Parse(buf.AsMemory(0, len));
                lock (inbox) inbox.Add(doc.RootElement.Clone());
            }
        });
        void Send(object m) => ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(m)), WebSocketMessageType.Text, true, CancellationToken.None).GetAwaiter().GetResult();
        JsonElement? Wait(string t, int ms = 2000, Func<JsonElement, bool>? where = null)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until)
            {
                hub.Tick();
                lock (inbox)
                {
                    var hit = inbox.FirstOrDefault(m => m.GetProperty("t").GetString() == t && (where is null || where(m)));
                    if (hit.ValueKind != JsonValueKind.Undefined) { inbox.Remove(hit); return hit; }
                }
                Thread.Sleep(20);
            }
            return null;
        }
        // Polls a state change that sends no reply — not a fixed sleep, which a slow CI
        // runner outlasts.
        void WaitFor(Func<bool> done, int ms = 2000)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until && !done()) { hub.Tick(); Thread.Sleep(20); }
        }

        Send(new { t = "hello", token = "nope", name = "x" });
        var denied = Wait("denied");
        yield return (denied?.GetProperty("why").GetString() == "forgotten", "an unknown token is turned away");
        Send(new { t = "mute", id = inst, on = true });
        Thread.Sleep(80); hub.Tick();
        yield return (e.Tracks.TryGetSnapshot(0, out var t0) && !t0.IsMuted, "nothing is accepted before pairing");

        Send(new { t = "pair", code = pairing.Code, name = "Anna's iPhone", screen = "Mixer", pg = 1 });
        var welcome = Wait("welcome");
        yield return (welcome?.GetProperty("token").GetString()?.Length > 20 && welcome?.GetProperty("host").GetString() == "Test Mac",
            "the code pairs: welcome with a token and the host's name");
        var proj = Wait("proj");
        yield return (proj is { } pj && pj.GetProperty("tracks").GetArrayLength() == 1 && pj.GetProperty("you").GetInt32() == inst,
            "the phone gets the project and is put on the instrument track");

        // The theme (specs/014 contracts/theme-message.md): the worn theme and both picks,
        // each once with its tokens, and sent again only when it changes.
        var theme = Wait("theme");
        bool ThemeOk(JsonElement? m, string on) => m is { } tm
            && tm.GetProperty("on").GetString() == on
            && tm.GetProperty("dark").GetString() == "test-dark" && tm.GetProperty("light").GetString() == "test-light"
            && tm.GetProperty("ink").GetArrayLength() == 2
            && tm.GetProperty("th").EnumerateObject().Select(p => p.Name).OrderBy(n => n).SequenceEqual(new[] { "test-dark", "test-light" })
            && tm.GetProperty("th").EnumerateObject().All(p => p.Value.GetProperty("c").EnumerateObject().Count() == 3
                && p.Value.GetProperty("c").TryGetProperty("BgApp", out _));
        yield return (ThemeOk(theme, "test-dark") && theme!.Value.GetProperty("th").GetProperty("test-dark").GetProperty("c").GetProperty("ShadowBevel").GetString() == "#FFFFFF12",
            "the phone is told the theme Nota wears and both picks, each with its colours");
        yield return (proj is { } pd && pd.GetProperty("dark").GetBoolean(), "the project still says dark for an older page");
        yield return (Wait("theme", 200) is null, "an unchanged theme is not sent again");
        host.Appearance = FakeHost.LightOn;
        var theme2 = Wait("theme");
        yield return (ThemeOk(theme2, "test-light") && theme2!.Value.GetProperty("th").GetProperty("test-light").GetProperty("dark").GetBoolean() == false,
            "a theme change in Nota reaches the phone");
        yield return (Wait("theme", 200) is null, "and is sent once");
        yield return (Wait("proj", 1000, m => !m.GetProperty("dark").GetBoolean()) is not null, "the project's dark flag follows the theme");
        // A skin's typeface and corners travel with its colours (specs/090 contracts/theme-message.md).
        host.Appearance = FakeHost.SkinOn;
        var skin = Wait("theme");
        var skinTh = skin?.GetProperty("th");
        yield return (skinTh is { } sk && sk.GetProperty("test-skin").GetProperty("font").GetString() == "IBM Plex Sans"
                && sk.GetProperty("test-skin").GetProperty("r").EnumerateObject().Count() == 7
                && sk.GetProperty("test-skin").GetProperty("r").GetProperty("card").GetDouble() == 0,
            "a skin's typeface and all seven corner radii reach the phone");
        yield return (skinTh is { } sb && !sb.GetProperty("test-light").TryGetProperty("font", out _) && !sb.GetProperty("test-light").TryGetProperty("r", out _),
            "a theme on the design scale carries neither a typeface nor radii");
        host.Appearance = FakeHost.DarkOn;
        yield return (Wait("theme") is not null, "leaving the skin re-sends the theme");
        yield return (hub.Devices.Count == 1 && hub.Devices[0].Name == "Anna's iPhone", "Nota lists the phone");

        // Clip previews on Scenes (#557; specs/090 contracts/clips-message.md): sent to a phone
        // on Scenes only, the whole grid once, then only what changed; notes capped.
        e.Session.AddMidiClip(e.Tracks.FindById(inst)!, 0, 8);
        e.Session.SetNotes(e.Tracks.FindById(inst)!, 0, new[] { new Nota.Engine.MidiNote(60, 0, 1, 0.8f), new Nota.Engine.MidiNote(64, 2, 2, 0.8f), new Nota.Engine.MidiNote(67, 4, 4, 0.8f) });
        yield return (Wait("clips", 300) is null, "no clip previews while the phone is off Scenes");
        Send(new { t = "sub", s = "Scenes" });
        var clips = Wait("clips");
        JsonElement? Slot(JsonElement? m, int scene) => m is { } cm
            ? cm.GetProperty("s").EnumerateArray().Cast<JsonElement?>().FirstOrDefault(x => x!.Value.GetProperty("id").GetInt32() == inst && x.Value.GetProperty("i").GetInt32() == scene)
            : null;
        var s0 = Slot(clips, 0);
        yield return (clips?.GetProperty("all").GetBoolean() == true && s0 is { } c0 && c0.GetProperty("k").GetString() == "n"
                && c0.GetProperty("n").GetArrayLength() == 3 && c0.GetProperty("col").GetString() == "#4FA3E0"
                && c0.GetProperty("nm").GetString()!.Length > 0 && c0.GetProperty("len").GetDouble() == 8
                && c0.GetProperty("n")[1].EnumerateArray().Select(v => v.GetInt32()).SequenceEqual(new[] { 16, 16, 64 }),
            "opening Scenes sends every filled slot: name, colour, length and its notes on the 1/64 grid");
        yield return (Wait("clips", 1500) is null, "an unchanged clip is not sent again");
        e.Session.SetNotes(e.Tracks.FindById(inst)!, 0, Enumerable.Range(0, 300).Select(i => new Nota.Engine.MidiNote(36 + i % 60, i * 8.0 / 300, 0.01, 0.8f)).ToArray());
        var edited = Wait("clips", 3000);
        var s0b = Slot(edited, 0);
        yield return (edited?.GetProperty("all").GetBoolean() == false && s0b is { } cb && cb.GetProperty("n").GetArrayLength() is > 0 and <= 128
                && edited.Value.GetProperty("s").GetArrayLength() == 1,
            "an edit re-sends just that slot, with at most 128 note bars");
        Send(new { t = "sub", s = "Mixer" });
        Thread.Sleep(60); hub.Tick();
        e.Session.SetNotes(e.Tracks.FindById(inst)!, 0, new[] { new Nota.Engine.MidiNote(48, 0, 1, 0.8f) });
        yield return (Wait("clips", 800) is null, "a phone off Scenes gets no previews when clips change");
        Send(new { t = "sub", s = "Scenes" });
        var again = Wait("clips");
        yield return (again?.GetProperty("all").GetBoolean() == true && Slot(again, 0)?.GetProperty("n").GetArrayLength() == 1,
            "coming back to Scenes sends the current grid once");
        // An audio clip's preview is its waveform: 48 magnitudes scaled to the loudest bucket.
        string rampWav = Path.Combine(Path.GetTempPath(), $"nota-remote-ramp-{Guid.NewGuid():N}.wav");
        var ramp = new float[48000 * 2];
        for (int i = 0; i < ramp.Length; i++) ramp[i] = (float)(0.8 * i / ramp.Length * Math.Sin(2 * Math.PI * 220 * i / 48000.0));
        using (var ww = new Nota.Infrastructure.WavWriter(rampWav, 48000, 1, WavBitDepth.Float32)) ww.WriteFrames(ramp, ramp.Length);
        int aud = e.Tracks.AddAudio().Id;
        bool audioIn = e.Session.AddAudioFile(e.Tracks.FindById(aud)!, 0, rampWav) != 0;
        var withAudio = Wait("clips", 3000, m => m.GetProperty("s").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == aud));
        var pk = withAudio?.GetProperty("s").EnumerateArray().First(x => x.GetProperty("id").GetInt32() == aud);
        var peaks = pk is { } pp && pp.TryGetProperty("p", out var pa) ? pa.EnumerateArray().Select(v => v.GetInt32()).ToArray() : Array.Empty<int>();
        yield return (audioIn && pk?.GetProperty("k").GetString() == "p" && peaks.Length == 48 && peaks.Max() == 99 && peaks.All(v => v is >= 0 and <= 99)
                && peaks[0] < peaks[^1],
            $"an audio clip's preview is 48 peaks scaled to its loudest part (first {peaks.FirstOrDefault()}, last {peaks.LastOrDefault()})");
        e.Tracks.Remove(e.Tracks.FindById(aud)!);
        try { File.Delete(rampWav); } catch { }

        // Groups on Scenes (#662; specs/102 contracts/session-message.md): a group comes with
        // its tracks' ids and no slots of its own; launching or stopping it acts on every track
        // below it, as the desktop's group slot does.
        int m1 = e.Tracks.AddInstrument().Id, m2 = e.Tracks.AddInstrument().Id;
        int grp = e.Tracks.Group(new[] { m1, m2 })?.Id ?? -1;
        foreach (int m in new[] { m1, m2 }) { e.Session.AddMidiClip(e.Tracks.FindById(m)!, 0, 4); e.Session.SetNotes(e.Tracks.FindById(m)!, 0, new[] { new Nota.Engine.MidiNote(60, 0, 1, 0.8f) }); }
        var gses = Wait("ses", 3000, m => m.GetProperty("tr").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == grp));
        var gEntry = gses?.GetProperty("tr").EnumerateArray().First(x => x.GetProperty("id").GetInt32() == grp);
        yield return (grp > 0 && gEntry is { } ge && ge.TryGetProperty("k", out var gk)
                && gk.EnumerateArray().Select(v => v.GetInt32()).SequenceEqual(new[] { m1, m2 }) && ge.GetProperty("c").GetArrayLength() == 0
                && !gses!.Value.GetProperty("tr").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() != grp && x.TryGetProperty("k", out _)),
            "Scenes lists a group with its tracks' ids and no slots of its own");
        bool Live(int id) => (int)e.Session.GetSlotState(e.Tracks.FindById(id)!, 0) is 2 or 3;
        Send(new { t = "launch", id = grp, i = 0 });
        WaitFor(() => Live(m1) && Live(m2));
        yield return (Live(m1) && Live(m2), "launching a group's slot launches each of its tracks' clips in that scene");
        Send(new { t = "stopSlot", id = grp });
        WaitFor(() => !Live(m1) && !Live(m2), 3000);
        yield return (!Live(m1) && !Live(m2), "a group's Stop stops each of its tracks");

        // The project follows the Arrangement's track order, not the engine's (#932): the engine
        // adds a new track after the return tracks, and the hub lists the regular tracks first
        // (each group immediately followed by its children) and the returns after them, so a
        // track added on the desktop shows before the returns in the phone's Mixer.
        lock (inbox) inbox.RemoveAll(m => m.GetProperty("t").GetString() == "proj");
        int revBus = e.Tracks.AddReturn()?.Id ?? -1, delBus = e.Tracks.AddReturn()?.Id ?? -1;
        int newAud = e.Tracks.AddAudio().Id;
        // The desktop puts a group where its topmost member was, so the phone sees the same
        // order: the group and its members, then the new audio track, then the returns.
        var ord = Wait("proj", 3000, m =>
        {
            var ids = m.GetProperty("tracks").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToList();
            return ids.SequenceEqual(new[] { inst, grp, m1, m2, newAud, revBus, delBus });
        });
        yield return (ord is not null,
            "the project lists the arrangement's order: the group with its members, then the new audio track before both returns (#932)");
        // A group in a group stays under it, as on the desktop: added last, the outer group brings its members along.
        var outer = e.Tracks.AddGroup();
        e.Tracks.SetGroup(e.Tracks.FindById(grp)!, outer);
        List<int> nestedIds = new();
        var nested = Wait("proj", 3000, m =>
        {
            nestedIds = m.GetProperty("tracks").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToList();
            return nestedIds.SequenceEqual(new[] { inst, newAud, outer.Id, grp, m1, m2, revBus, delBus });
        });
        yield return (nested is not null, $"a group inside a group is listed under it, before the returns (got {string.Join(",", nestedIds)})");
        // 40 groups deep: no track is left out.
        var chain = new List<Nota.Engine.Track> { outer };
        for (int i = 0; i < 40; i++)
        {
            var g = e.Tracks.AddGroup();
            e.Tracks.SetGroup(chain[^1], g);
            chain.Add(g);
        }
        var deepIds = new[] { inst, newAud }.Concat(Enumerable.Reverse(chain).Select(g => g.Id)).Concat(new[] { grp, m1, m2, revBus, delBus }).ToArray();
        var deep = Wait("proj", 3000, m => m.GetProperty("tracks").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).SequenceEqual(deepIds));
        yield return (deep is not null, "tracks more than 32 groups deep are still listed");
        e.Tracks.SetGroup(e.Tracks.FindById(grp)!, null);
        foreach (var g in chain) e.Tracks.Remove(g);

        // specs/107 (contracts/remote-focus.md): Nota's Session selection rides on `ses` as `sel`.
        host.SessionSelection = new RemoteSessionSelection(true, false, m1, 0);
        bool SelIs(JsonElement m, Func<JsonElement, bool> ok) => m.TryGetProperty("sel", out var sv) && ok(sv);
        var sSlot = Wait("ses", 3000, m => SelIs(m, sv => sv.ValueKind == JsonValueKind.Object && sv.TryGetProperty("id", out var si) && si.GetInt32() == m1 && sv.GetProperty("i").GetInt32() == 0));
        host.SessionSelection = new RemoteSessionSelection(false, true, 0, 0);
        var sRow = Wait("ses", 3000, m => SelIs(m, sv => sv.ValueKind == JsonValueKind.Object && sv.TryGetProperty("row", out var sr) && sr.GetInt32() == 0));
        host.SessionSelection = RemoteSessionSelection.None;
        var sNone = Wait("ses", 3000, m => SelIs(m, sv => sv.ValueKind == JsonValueKind.Null));
        // specs/108: the desktop's Session grid orientation rides in `ses` as `ax`.
        host.SessionAcross = true;
        var sAx = Wait("ses", 3000, m => m.TryGetProperty("ax", out var ax) && ax.GetString() == "across");
        host.SessionAcross = false;
        var sNoAx = Wait("ses", 3000, m => !m.TryGetProperty("ax", out _));
        yield return (sSlot is not null && sRow is not null && sNone is not null, "Scenes gets Nota's selection: a slot, a scene row, then none");
        yield return (sAx is not null && sNoAx is not null, "Scenes gets Nota's grid orientation: ax = across, then none (specs/108)");

        // The controller's focus as `foc`, sent on change only.
        void Drain(string t) { lock (inbox) inbox.RemoveAll(m => m.GetProperty("t").GetString() == t); }
        Drain("foc");
        int comp = e.Tracks.FindById(inst)?.Devices.AddAudioEffectIndex(1) ?? -1, eq3 = e.Tracks.FindById(inst)?.Devices.AddAudioEffectIndex(16) ?? -1;
        host.ControllerFocus = new RemoteControllerFocus("KeyLab", "device", 0, inst, "Bass", e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(eq3) ?? "", eq3, 1, 4, "Filter", 0, 0);
        var foc = Wait("foc", 3000, m => m.GetProperty("on").GetBoolean() && m.GetProperty("pg").GetInt32() == 1);
        Drain("foc");
        Thread.Sleep(150); hub.Tick(); hub.Tick();
        var focAgain = Wait("foc", 300);
        yield return (foc is { } fo && fo.GetProperty("dev").GetString() == (e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(eq3) ?? "") && fo.GetProperty("md").GetInt32() == eq3
                && fo.GetProperty("pn").GetInt32() == 4 && fo.GetProperty("tn").GetString() == "Bass" && focAgain is null,
            "the controller's focus reaches the phone once, with device, page and its Macros index");
        host.ControllerFocus = null;
        var off = Wait("foc", 3000, m => !m.GetProperty("on").GetBoolean());
        yield return (off is not null, "no controller: the phone is told the focus is off");

        // Macros follow the focus on a phone that follows Nota, and a pick on the phone stays.
        host.SelectedTrackId = inst;
        Send(new { t = "follow", on = true });
        Send(new { t = "sub", s = "Macros", i = 0 });
        Wait("mac", 3000);
        Drain("mac");
        host.ControllerFocus = new RemoteControllerFocus("KeyLab", "device", 0, inst, "Bass", e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(comp) ?? "", comp, 0, 2, "", 0, 0);
        var mFol = Wait("mac", 3000, m => m.GetProperty("di").GetInt32() > 1
            && m.GetProperty("devs")[m.GetProperty("di").GetInt32()].GetString()!.StartsWith(e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(comp) ?? ""));   // a device of many knobs is paged ("· 1/3")
        Drain("mac");
        Send(new { t = "sub", s = "Macros", i = 1, id = inst });
        var mPick = Wait("mac", 3000, m => m.GetProperty("di").GetInt32() == 1);   // the first device: 0 is the track itself
        Drain("mac");
        Thread.Sleep(100); hub.Tick();
        var mStay = Wait("mac", 300, m => m.GetProperty("di").GetInt32() != 1);
        yield return (mFol is not null && mPick is not null && mStay is null, "Macros turn to the controller's device; a pick on the phone stays until the focus moves");
        // Moved while Scenes showed: opening Macros keeps the controller's device, though the
        // phone sends its old pick (review of #930).
        Send(new { t = "sub", s = "Scenes" });
        WaitFor(() => false, 200);
        host.ControllerFocus = new RemoteControllerFocus("KeyLab", "device", 0, inst, "Bass", e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(eq3) ?? "", eq3, 0, 2, "", 0, 0);
        Wait("foc", 3000, m => m.GetProperty("on").GetBoolean() && m.GetProperty("md").GetInt32() == eq3);
        Drain("mac");
        Send(new { t = "sub", s = "Macros", i = 0 });
        var mOpen = Wait("mac", 3000);
        yield return (mOpen is { } mo && mo.GetProperty("di").GetInt32() > 1
                && mo.GetProperty("devs")[mo.GetProperty("di").GetInt32()].GetString()!.StartsWith(e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(eq3) ?? ""),
            "Macros opened after the controller moved keep the controller's device");
        host.ControllerFocus = null;
        Send(new { t = "follow", on = false });

        // specs/114: Macros walks the chain one device at a time with the controller's pages, and
        // an LED frame comes with it; nav moves device and page, at the ends it stays.
        Drain("mac"); Drain("led");
        Send(new { t = "nav", s = "deviceAt", i = 2 });
        var mDev = Wait("mac", 3000, m => m.GetProperty("di").GetInt32() == 2 && m.TryGetProperty("pgs", out var pgs) && pgs.GetArrayLength() == 2);
        Send(new { t = "nav", s = "pageAt", i = 1 });
        var mPage = Wait("mac", 3000, m => m.GetProperty("di").GetInt32() == 2 && m.GetProperty("pg").GetInt32() == 1);
        yield return (mDev is { } md2 && md2.GetProperty("devs")[2].GetString() == (e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(comp) ?? "")
                && mPage is { } mp && mp.GetProperty("pgs")[1].GetString() == "Sidechain" && mp.GetProperty("k")[0].GetProperty("n").GetString() == "SC HP",
            "Macros: one entry per device; nav picks the Compressor and its Sidechain page, its knobs follow");
        var led = Wait("led", 3000, m => m.GetProperty("di").GetInt32() == 2 && m.GetProperty("pg").GetInt32() == 1);
        var ledFrame = led is { } lf ? Nota.Application.Displays.LedFrame.FromRle4(Convert.FromBase64String(lf.GetProperty("f").GetString()!)) : null;
        yield return (led is { } l1 && l1.GetProperty("w").GetInt32() == 128 && l1.GetProperty("h").GetInt32() == 48 && l1.GetProperty("enc").GetString() == "rle4"
                && ledFrame is not null && ledFrame.Dots.Count(d => d > 0) > 100,
            "Macros: an LED frame of the page arrives, 128 × 48 RLE4 that decodes to a lit picture");
        Drain("led");
        Thread.Sleep(120); hub.Tick(); hub.Tick();
        var ledStill = Wait("led", 300);
        yield return (ledStill is null, "Macros: an unchanged frame is not sent again");
        Send(new { t = "nav", s = "page", i = 1 });   // past the last page
        Thread.Sleep(80); hub.Tick();
        var mPast = Wait("mac", 300, m => m.GetProperty("di").GetInt32() == 2 && m.GetProperty("pg").GetInt32() != 1);   // the Compressor, another page
        yield return (mPast is null, "Macros: Page ▶ on the last page stays");

        // A press that names a page the phone no longer shows drives nothing; the shown page does.
        int scHp = Enumerable.Range(0, e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameterCount(comp) ?? 0).First(k => (e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameterName(comp, k) ?? "") == "SC HP");
        float scHp0 = e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameter(comp, scHp) ?? 0;
        int learnCalls0 = host.PhoneControlCalls;
        Send(new { t = "mac", i = 0, v = 0.9, ph = 1, id = inst, di = 2, pg = 0 });
        Send(new { t = "mac", i = 0, v = 0.95, ph = 2, id = inst, di = 2, pg = 0 });
        Thread.Sleep(80); hub.Tick(); hub.Tick();
        float scHpStale = e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameter(comp, scHp) ?? 0;
        int learnCallsStale = host.PhoneControlCalls - learnCalls0;
        Send(new { t = "mac", i = 0, v = 0.9, ph = 1, id = inst, di = 2, pg = 1 });
        Send(new { t = "mac", i = 0, v = 0.9, ph = 2, id = inst, di = 2, pg = 1 });
        WaitFor(() => { hub.Tick(); return (e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameter(comp, scHp) ?? 0) != scHp0; }, 2000);
        yield return (scHpStale == scHp0 && learnCallsStale == 0 && (e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameter(comp, scHp) ?? 0) != scHp0,
            "Macros: a touch from a page the phone no longer shows changes nothing (not even MIDI Learn); one from the shown page does");
        // A move and release with no press on this connection (the phone reconnected mid-touch) drive nothing.
        int scLp = Enumerable.Range(0, e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameterCount(comp) ?? 0).First(k => (e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameterName(comp, k) ?? "") == "SC LP");
        float scLp0 = e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameter(comp, scLp) ?? 0;
        Send(new { t = "mac", i = 1, v = 0.05, ph = 0 });
        Send(new { t = "mac", i = 1, v = 0.05, ph = 2 });
        Thread.Sleep(80); hub.Tick(); hub.Tick();
        yield return ((e.Tracks.FindById(inst)?.Devices.GetAudioEffectParameter(comp, scLp) ?? 0) == scLp0, "Macros: a move without its press on this connection changes nothing");

        // Macros follows the controller to another track (on by default), not when the phone turns
        // it off, and catches up when it is turned back on.
        RemoteControllerFocus FocusOn(int track) => new("KeyLab", "device", 0, track, "", "Synth", -1, 0, 1, "", 0, 0)
            { Address = Nota.Application.Controllers.DeviceAddress.Instrument(track) };
        Drain("mac");
        host.ControllerFocus = FocusOn(m1);
        var mFollowTrack = Wait("mac", 3000, m => m.GetProperty("id").GetInt32() == m1);
        Send(new { t = "mfollow", on = false });
        Drain("mac");
        host.ControllerFocus = FocusOn(inst);
        Thread.Sleep(80); hub.Tick(); hub.Tick();
        var mStayed = Wait("mac", 400, m => m.GetProperty("id").GetInt32() == inst);
        Send(new { t = "mfollow", on = true });
        var mCaught = Wait("mac", 3000, m => m.GetProperty("id").GetInt32() == inst);
        yield return (mFollowTrack is not null && mStayed is null && mCaught is not null,
            "Macros follows the controller to another track; with Follow off it stays, turned on it catches up");

        // Stepping back onto the track the controller is on takes the controller's device and page
        // (its focus didn't move, so no foc arrives), not the track's instrument.
        host.ControllerFocus = new RemoteControllerFocus("KeyLab", "device", 0, inst, "", e.Tracks.FindById(inst)?.Devices.GetAudioEffectName(comp) ?? "", comp, 1, 2, "Sidechain", 0, 0)
            { Address = new Nota.Application.Controllers.DeviceAddress(inst, Nota.Application.Controllers.FocusSection.Audio, comp) };
        Wait("mac", 3000, m => m.GetProperty("id").GetInt32() == inst && m.GetProperty("di").GetInt32() == 2 && m.GetProperty("pg").GetInt32() == 1);
        var away = Enumerable.Range(0, e.Tracks.Count).Select(k => e.Tracks.TryGetSnapshot(k, out var ti) ? ti : default).Where(ti => ti.Kind != Nota.Engine.TrackKind.Return && ti.Id > 0).Select(ti => ti.Id).ToList();
        int dir = away.IndexOf(inst) > 0 ? -1 : 1;
        Send(new { t = "nav", s = "track", i = dir });
        Wait("mac", 3000, m => m.GetProperty("id").GetInt32() != inst);
        Drain("mac");
        Send(new { t = "nav", s = "track", i = -dir });
        var mBack = Wait("mac", 3000, m => m.GetProperty("id").GetInt32() == inst);
        yield return (mBack is { } mb && mb.GetProperty("di").GetInt32() == 2 && mb.GetProperty("pg").GetInt32() == 1,
            "Macros: stepping onto the controller's track lands on its device and page, not the instrument");
        host.ControllerFocus = null;
        Send(new { t = "sub", s = "Scenes" });
        Drain("led");
        Thread.Sleep(120); hub.Tick(); hub.Tick();
        yield return (Wait("led", 300) is null, "Macros closed: no LED frames");
        e.Tracks.FindById(inst)!.Devices.RemoveAudioEffectOrThrow(eq3); e.Tracks.FindById(inst)!.Devices.RemoveAudioEffectOrThrow(comp);

        // Holding a queued slot or scene cancels its launch (#480): launched one beat into a
        // 4-beat quantum, the launches wait; the phone's cancel withdraws them before the bar.
        double quant0 = e.Session.LaunchQuantizationBeats;
        e.Session.SetLaunchQuantization(4); e.Transport.Seek(1);
        var tiny = new float[64 * 2];
        bool Queued(int id) => (int)e.Session.GetSlotState(e.Tracks.FindById(id)!, 0) == 2;
        bool Rendered(Func<bool> done) { e.RenderOffline(tiny, 64, null); return done(); }
        Send(new { t = "launch", id = grp, i = 0 });
        WaitFor(() => Queued(m1) && Queued(m2));
        Send(new { t = "cancel", id = grp, i = 0 });
        WaitFor(() => Rendered(() => !Live(m1) && !Live(m2)));
        yield return (!Live(m1) && !Live(m2), $"cancel on a queued group slot withdraws each track's launch ({(int)e.Session.GetSlotState(e.Tracks.FindById(m1)!, 0)}, {(int)e.Session.GetSlotState(e.Tracks.FindById(m2)!, 0)})");
        Send(new { t = "scene", i = 0 });
        WaitFor(() => Queued(m1) && Queued(m2));
        // The Session message names what waits: the row (q) and each track's waiting slot (w).
        var qses = Wait("ses", 3000, m => m.TryGetProperty("q", out var q) && q.EnumerateArray().Any(v => v.GetInt32() == 0)
            && m.GetProperty("tr").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == m1 && x.TryGetProperty("w", out var wv) && wv.GetInt32() == 0));
        yield return (qses is not null, "the Session message lists the queued row (q) and the track's waiting slot (w)");
        Send(new { t = "cancelScene", i = 0 });
        WaitFor(() => Rendered(() => !Live(m1) && !Live(m2)));
        yield return (!Live(m1) && !Live(m2), "cancelScene withdraws a queued scene launch");
        e.Transport.Stop(); e.Transport.Seek(0); e.Session.SetLaunchQuantization(quant0);
        e.Tracks.Remove(e.Tracks.FindById(m1)!); e.Tracks.Remove(e.Tracks.FindById(m2)!); e.Tracks.Remove(e.Tracks.FindById(grp)!);

        // A big grid at the real UI clock (33 ms): an edit that keeps a slot's state and length
        // (only its notes change) still reaches the phone within a second — the sweep is sized
        // by time, not by a fixed number of slots per tick.
        var big = Enumerable.Range(0, 15).Select(_ => e.Tracks.AddInstrument().Id).ToArray();
        int scenesBefore = e.Session.SceneCount;
        while (e.Session.SceneCount < 32) e.Session.AddScene();
        foreach (var bt in big.Prepend(inst))
            for (int sc = 1; sc < 32; sc++) { e.Session.AddMidiClip(e.Tracks.FindById(bt)!, sc, 4); e.Session.SetNotes(e.Tracks.FindById(bt)!, sc, new[] { new Nota.Engine.MidiNote(60, 0, 1, 0.8f) }); }
        Send(new { t = "sub", s = "Mixer" });
        Thread.Sleep(60); hub.Tick();
        Send(new { t = "sub", s = "Scenes" });
        Wait("clips", 3000);
        for (int k = 0; k < 40; k++) { hub.Tick(); Thread.Sleep(33); }
        lock (inbox) inbox.RemoveAll(m => m.GetProperty("t").GetString() == "clips");
        int far = big[^1];
        e.Session.SetNotes(e.Tracks.FindById(far)!, 31, new[] { new Nota.Engine.MidiNote(72, 1, 2, 0.8f) });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        JsonElement? farMsg = null;
        while (sw.ElapsedMilliseconds < 2500 && farMsg is null)
        {
            hub.Tick();
            lock (inbox)
            {
                var hit = inbox.FirstOrDefault(m => m.GetProperty("t").GetString() == "clips"
                    && m.GetProperty("s").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == far && x.GetProperty("i").GetInt32() == 31));
                if (hit.ValueKind != JsonValueKind.Undefined) farMsg = hit;
            }
            Thread.Sleep(33);
        }
        long farMs = sw.ElapsedMilliseconds;
        yield return TimingBudget.Check(farMsg is not null, farMs < 1000, $"on a 16 × 32 grid at a 33 ms tick a note edit reaches the phone within a second ({farMs} ms)");
        foreach (var bt in big) e.Tracks.Remove(e.Tracks.FindById(bt)!);
        while (e.Session.SceneCount > scenesBefore && e.Session.RemoveScene(e.Session.SceneCount - 1)) { }
        Send(new { t = "sub", s = "Mixer" });

        const string ccPort = "remote-cc";
        e.Midi.AddTestPort(ccPort);
        var receiver = e.Tracks.AddInstrument(Nota.Engine.InstrumentKind.ExternalMidi);
        receiver.SetExternalMidi("test:" + ccPort, 3);
        receiver.SetMidiSources([inst]);
        Loudest(e, 2);
        e.Poll();
        e.Midi.ReadTestOutput(ccPort);
        byte[][] ReadCc()
        {
            e.Poll();
            return e.Midi.ReadTestOutput(ccPort).Select(x => x.Bytes)
                .Where(b => b.Length == 3 && (b[0] & 0xf0) == 0xb0 && b[1] == 23).ToArray();
        }

        Send(new { t = "cc", id = inst, cc = 23, value = 83, channel = 16 });
        Send(new { t = "cc", id = inst, cc = 23, value = 0, channel = 17 });
        Send(new { t = "cc", id = inst, cc = 23, value = 128, channel = 1 });
        Send(new { t = "cc", id = inst + 1, cc = 23, value = 1, channel = 1 });
        Send(new { t = "ping", c = 1 });
        yield return (Wait("pong") is not null, "a ping is answered");

        Loudest(e, 2);
        yield return (ReadCc() is [[0xbf, 23, 83]],
            "phone CC reaches channel 16 over the selected track and rejects invalid or stale input");
        access = RemoteAccess.PlayNotes;
        Send(new { t = "cc", id = inst, cc = 23, value = 9, channel = 1 });
        Send(new { t = "ping", c = 4 });
        Wait("pong");
        Loudest(e, 2);
        yield return (ReadCc().Length == 0, "notes-only phones cannot change a controller");
        e.Tracks.Remove(receiver);
        access = RemoteAccess.Control;
        Send(new { t = "on", p = 60, v = 0.9 });
        Thread.Sleep(60);
        float note = Loudest(e);
        yield return (note > 0.005f, $"a pad hit from the phone sounds on its track (rms={note:F4})");

        // Expressive keys: the held note bends an octave (C4 → C5) through the phone's "x".
        yield return (proj is { } pm && pm.GetProperty("tracks")[0].TryGetProperty("mpe", out var mf) && mf.GetBoolean(),
            "the project marks a track whose instrument takes MPE");
        Send(new { t = "x", p = 60, d = 0, v = 12.0 });
        Send(new { t = "x", p = 61, d = 0, v = 12.0 });   // not held: ignored
        Thread.Sleep(60);
        var xb = new float[512 * 2 * 12];
        { var b = new float[512 * 2]; for (int k = 0; k < 4; k++) e.RenderOffline(b, 512, 48000); for (int k = 0; k < 12; k++) { e.RenderOffline(b, 512, 48000); Array.Copy(b, 0, xb, k * 1024, 1024); } }
        double c4 = Goertzel(xb, 261.63), c5 = Goertzel(xb, 523.25);
        yield return (c5 > c4 * 4, $"the phone's expression bends its held note (C4/C5 energy {c4:E1}/{c5:E1})");

        // Dropping the link releases the held note (as when a gamepad is unplugged).
        ws.Abort();
        cts.Cancel();
        Thread.Sleep(200);
        hub.Tick();
        Loudest(e, 60);
        float after = Loudest(e, 4);
        yield return (after < 1e-3f, $"a phone that drops has its held notes released (rms={after:F5})");
        yield return (hub.Devices.Count == 0, "the dropped phone leaves the list");

        // Reconnect with the token, then the mixer.
        string token = welcome!.Value.GetProperty("token").GetString()!;
        ws = new ClientWebSocket();
        ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), CancellationToken.None).GetAwaiter().GetResult();
        cts = new CancellationTokenSource();
        lock (inbox) inbox.Clear();
        reader = Task.Run(async () =>
        {
            var buf = new byte[1 << 16];
            while (ws.State == WebSocketState.Open && !cts.IsCancellationRequested)
            {
                int len = 0;
                WebSocketReceiveResult r;
                try
                {
                    do { r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, len, buf.Length - len), cts.Token); len += r.Count; }
                    while (!r.EndOfMessage);
                }
                catch { break; }
                if (r.MessageType == WebSocketMessageType.Close) break;
                var doc = JsonDocument.Parse(buf.AsMemory(0, len));
                lock (inbox) inbox.Add(doc.RootElement.Clone());
            }
        });
        Send(new { t = "hello", token, name = "Anna's iPhone", screen = "Mixer", pg = 1 });
        yield return (Wait("welcome") is not null && !Wait("welcome", 200).HasValue, "the token reconnects without a code");
        var mix = Wait("mix");
        yield return (mix is { } mx && mx.GetProperty("ch").GetArrayLength() == e.Tracks.Count, "the Mixer screen gets channel state");


        // The phone's ping claims the notes it holds: a lost off (a browser swallowed the
        // pointer-up) is healed by the next ping, and a genuinely held note is left alone.
        Send(new { t = "on", p = 64, v = 0.9 });
        Thread.Sleep(60);
        float ringing = Loudest(e);
        Send(new { t = "ping", c = 2, rtt = 4, h = new int[0] });
        Thread.Sleep(100);
        Loudest(e, 30);
        float healed = Loudest(e, 4);
        yield return (ringing > 0.005f && healed < 1e-3f,
            $"a note the phone stops claiming in its ping is released (rms={ringing:F4}→{healed:F5})");
        Send(new { t = "on", p = 65, v = 0.9 });
        Thread.Sleep(60);
        Send(new { t = "ping", c = 3, rtt = 4, h = new[] { 65 } });
        Thread.Sleep(100);
        yield return (Loudest(e) > 0.005f, "a note the phone still claims keeps sounding");
        Send(new { t = "off", p = 65 });
        Loudest(e, 30);

        float remoteVol0 = e.Tracks.TryGetSnapshot(0, out var rv0) ? rv0.Volume : -1;
        Send(new { t = "vol", id = inst, v = 0.5, ph = 2 });
        Send(new { t = "mute", id = inst, on = true });
        WaitFor(() => e.Tracks.TryGetSnapshot(0, out var t) && Math.Abs(t.Volume - 0.5f) < 1e-3 && t.IsMuted && host.Refreshes > 0);
        yield return (e.Tracks.TryGetSnapshot(0, out var t1) && Math.Abs(t1.Volume - 0.5f) < 1e-3 && t1.IsMuted, "fader and mute from the phone reach the track");
        // A phone touch is one undo step (specs/009-mix-param-undo).
        e.History.Undo();
        e.Tracks.TryGetSnapshot(0, out var tu);
        yield return (tu.Volume == remoteVol0, $"undo takes back the phone's fader move ({tu.Volume}, want {remoteVol0})");
        e.History.Redo();
        yield return (host.Refreshes > 0, "Nota redraws after a phone edit");
        Send(new { t = "play" });
        WaitFor(() => host.Plays == 1);
        yield return (host.Plays == 1, "transport goes through Nota's transport");


        var map = new ArticulationMap { Name = "Strings" };
        map.Articulations.Add(new() { Id = 7, Name = "Long", ColorArgb = 0xFF3481CB, Actions = { new() { Kind = MidiActionKind.Keyswitch, Data1 = 20, Data2 = 90 } } });
        map.Articulations.Add(new() { Id = 9, Name = "Hidden", Enabled = false });
        yield return (ArticulationMapAssignment.Assign(e.Tracks.FindById(inst), map), "loaded a track map");
        Send(new { t = "sub", s = "CC" });
        var art = Wait("art", 3000, m => m.TryGetProperty("items", out _));
        yield return (art is { } view && view.GetProperty("maps")[0].GetProperty("name").GetString() == "Strings"
            && view.GetProperty("items")[0].GetProperty("color").GetString() == "#3481CB"
            && view.GetProperty("items").GetArrayLength() == 1 && view.GetProperty("count").GetInt32() == 2,
            "Remote lists loaded maps and enabled articulations for the selection");
        string revision = art?.GetProperty("revision").GetString() ?? "";
        void Assign(int i) => Send(new { t = "art", id = inst, i, s = revision });
        Assign(7);
        WaitFor(() => host.Notes.Articulation == 7);
        yield return (host.Notes.Articulation == 7, "assign a technique to selected notes");
        Assign(0);
        WaitFor(() => host.Notes.Articulation == 0);
        yield return (host.Notes.Articulation == 0, "clear the selection's technique");
        Assign(9);
        Send(new { t = "art", id = inst, i = 7, s = "stale" });
        Send(new { t = "art", id = inst + 1, i = 7, s = revision });
        Send(new { t = "ping", c = 5 });
        Wait("pong");
        hub.Tick();
        yield return (host.Notes.Articulation == 0, "reject disabled, stale and wrong-track assignments");
        Drain("toast");
        access = RemoteAccess.PlayNotes;
        Assign(7);
        Wait("toast");
        yield return (host.Notes.Articulation == 0, "notes-only phones cannot assign articulations");
        Send(new { t = "mute", id = inst, on = false });
        var toast = Wait("toast");
        yield return (toast is not null && e.Tracks.TryGetSnapshot(0, out var t2) && t2.IsMuted, "a play-only phone can't change the mixer, and is told why");

        access = RemoteAccess.Control;
        int activity = hub.ActivityCount;
        Send(new { t = "mute", id = inst, on = true });
        bool queued = SpinWait.SpinUntil(() => hub.ActivityCount > activity, 2000);
        e.Reset();
        var replacement = e.Tracks.AddInstrument();
        hub.Tick();
        yield return (queued && inst == replacement.Id && replacement.TryGetSnapshot(out var fresh) && !fresh.IsMuted,
            "a queued mixer edit for a closed project cannot mute a track with a reused ID");

        foreach (var r in OlderPhone(e, hub, pairing, port)) yield return r;
        foreach (var r in RemoteControllerTests.Run(e, hub, pairing, port)) yield return r;
        foreach (var r in EveryPageFrame(e, hub, host)) yield return r;

        // Forgetting in Nota drops the phone and its token.
        hub.Forget(hub.Devices[0].DeviceId);
        yield return (Wait("denied")?.GetProperty("why").GetString() == "forgotten", "forgetting the phone in Nota tells it to pair again");
        yield return (pairing.Authenticate(token) is null, "the forgotten token no longer works");

        cts.Cancel();
        try { ws.Abort(); } catch { }
        server.StopAsync().GetAwaiter().GetResult();
    }
}
