// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// specs/114: the LED display Nota renders for the phone's Macros screen. The frame itself (dots,
// font, RLE4 on the wire), then every built-in device: each controller page has its own picture,
// that picture draws on a fresh device through the C ABI without throwing and lights the graph
// area, and turning a knob changes it. NOTA_DISPLAY_DUMP=<dir> writes each page as ASCII for a
// look by eye.

using Nota.Application;
using Nota.Application.Controllers;
using Nota.Application.Displays;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class DisplayTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Frame()) yield return r;
        foreach (var r in EveryDevice()) yield return r;
        foreach (var r in TracksAndPads()) yield return r;
        foreach (var r in SyncedKnobs()) yield return r;
        foreach (var r in SynthChoices()) yield return r;
    }

    // specs/163: a filter that is off and the voices of Unison are drawn as the synth plays them.
    private static IEnumerable<(bool, string)> SynthChoices()
    {
        using var engine = new Nota.Engine.Engine();
        var session = new DisplaySession(engine, () => 0);
        var track = engine.Tracks.AddInstrument();
        var d = DeviceWalk.For(track, a => FocusedDevice.Build(engine.Tracks, a, null), new WalkSurface(engine.Tracks.ReturnCount, session.Pads))
            .First(w => w.TypeKey == "builtin:inst:synth");
        void Set(string name, double v)
        {
            int i = Enumerable.Range(0, track.Devices.GetPluginParameterCount(-1)).First(p => track.Devices.GetPluginParameterName(-1, p) == name);
            track.Devices.SetPluginParameter(-1, i, (float)v);
        }
        LedFrame Draw(int page) { session.NextTick(); return LedFrame.FromRle4(session.Render(d, page).Bytes!)!; }
        string Filter()   // the left pane, without the names and the knobs
        {
            var f = Draw(0);
            return string.Concat(Enumerable.Range(0, 79 * 36).Select(i => (char)('a' + f[i % 79, 8 + i / 79])));
        }

        Set("Filter Type", 1 / 3.0); Set("Cutoff", 0.3); string on = Filter();
        Set("Filter Type", 0); string offLow = Filter();
        Set("Cutoff", 0.8); string offHigh = Filter();
        yield return (on != offLow && offLow == offHigh, "displays: a synth's filter that is off is drawn flat, whatever its cutoff");

        // The knob's four steps are 1, 2, 4 and 7 voices: more lines each time.
        var lines = new[] { 0, 1 / 3.0, 2 / 3.0, 1 }.Select(v => { Set("Unison", v); return Lit(Draw(1)); }).ToArray();
        yield return (lines[0] < lines[1] && lines[1] < lines[2] && lines[2] < lines[3], $"displays: Unison draws its 1, 2, 4 and 7 voices ({string.Join(", ", lines)} dots)");
    }

    // specs/163: the track itself, a Drum Rack's pad and a group, as the surfaces walk them.
    private static IEnumerable<(bool, string)> TracksAndPads()
    {
        using var engine = new Nota.Engine.Engine();
        long now = 0;
        var session = new DisplaySession(engine, () => now);
        List<WalkedDevice> Walk(Nota.Engine.Track t)
            => DeviceWalk.For(t, a => FocusedDevice.Build(engine.Tracks, a, null), new WalkSurface(engine.Tracks.ReturnCount, session.Pads));
        LedFrame Draw(WalkedDevice d, int page) { session.NextTick(); return LedFrame.FromRle4(session.Render(d, page).Bytes!)!; }

        string wav = Path.Combine(Path.GetTempPath(), $"nota-display-{Guid.NewGuid():N}.wav");
        WriteBurst(wav);
        try
        {
            var audio = engine.Tracks.AddAudio();
            audio.Name = "Break";
            audio.Clips.AddAudio(wav, 0);
            var rack = engine.Tracks.AddInstrument();
            rack.Devices.TrySetBuiltinInstrument(DeviceWalk.DrumRackKind);
            var group = engine.Tracks.AddGroup()!;
            engine.Tracks.SetGroup(audio, group);

            var a = Walk(audio);
            yield return (a.Count == 1 && a[0].TypeKey == DeviceWalk.AudioTrack && a[0].Pages[0].Knobs[0] is { Name: "Volume" } && a[0].Pages[0].Knobs[1] is { Name: "Pan" },
                "track screens: an audio track without devices still has its own entry with Volume and Pan");
            var wave = Draw(a[0], 0);
            int lit = Lit(wave);
            audio.Clips.Remove(0);
            now += 5000;
            int empty = Lit(Draw(a[0], 0));
            // The clip is one beat long, about a tenth of the width.
            yield return (lit > empty + 80, $"track screens: an audio track draws its clip's wave ({lit} dots, {empty} without the clip)");

            var g = Walk(group);
            yield return (g[0].TypeKey == DeviceWalk.GroupTrack && Lit(Draw(g[0], 0)) > 20, "track screens: a group has its own entry and picture");

            var bare = Walk(rack);
            yield return (bare[1].Pages[0] is { Name: DeviceWalk.PadPage } page && page.Knobs.All(k => k is null) && Lit(Draw(bare[1], 0)) > 100,
                "pad screen: a Drum Rack without pads keeps the page, with a hint and no knobs");
            foreach (int note in new[] { 36, 38 }) rack.Rack.SetChainTriggerNote(rack.Rack.AddSamplerChain(wav, 60, false), note);
            var pads = Walk(rack);
            var idle = Draw(pads[1], 0);
            yield return (pads[1].ExtraPages == 1 && pads[1].Pages[0].Knobs.Count(k => k is not null) == 8 && Lit(idle) > 300,
                $"pad screen: a sampled pad shows its wave and eight knobs ({Lit(idle)} dots)");
            int seq = session.Render(pads[1], 0).Seq;
            now += 700;
            Draw(pads[1], 0);
            yield return (session.Render(pads[1], 0).Seq == seq, "pad screen: at rest no new picture is made");

            var knob = pads[1].Pages[0].Knobs[0]!;
            double was = ControlParams.Get(rack, knob);
            ControlParams.Set(engine.Automation, rack, knob, 0.3);
            yield return (Math.Abs(ControlParams.Get(rack, knob) - 0.3) < 0.02 && Math.Abs(was - 0.3) > 0.1 && Differs(idle, Draw(pads[1], 0)),
                "pad screen: turning the pad's Volume changes it and its wave");

            // Two phones on one rack: a pad held on the first is not held on the second.
            PadFocus one = session.NewPads(), two = session.NewPads();
            int Pad(PadFocus p) => DeviceWalk.For(p, rack, pads)[1].Pages[0].Knobs[0]!.DeviceIndex;
            void Read(float first, float second)
            {
                now += 33;
                PadReading[] at = [new(rack.Devices.EffectRackAt(-1).GetChainId(0), first, 0.5f), new(rack.Devices.EffectRackAt(-1).GetChainId(1), second, 0.5f)];
                one.Update(rack.Id, at);
                two.Update(rack.Id, at);
            }
            Read(0, -1);
            one.Hold(rack.Id, one, 5000);
            Read(-1, 0);
            yield return (Pad(one) == 0 && Pad(two) == 1, $"pad screen: a pad held on one phone leaves the other following the hits ({Pad(one)}, {Pad(two)})");
            var mine = DeviceWalk.For(one, rack, pads)[1];
            var other = DeviceWalk.For(two, rack, pads)[1];
            yield return (mine.Pages.Count == pads[1].Pages.Count && DisplaySession.Key(mine, 0) != DisplaySession.Key(other, 0) && DisplaySession.Key(mine, 1) == DisplaySession.Key(other, 1),
                "pad screen: each phone has its own Pad picture and shares the rack's other pages");
        }
        finally { File.Delete(wav); }
    }

    // FR-026: while a delay follows the tempo, the Time knobs turn the note values.
    private static IEnumerable<(bool, string)> SyncedKnobs()
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddAudio();
        int at = track.Devices.AddAudioEffectIndex(DevicePageCatalog.Known.First(k => k.TypeKey == "builtin:fx:delay").Kind);
        var device = FocusedDevice.Build(engine.Tracks, new DeviceAddress(track.Id, FocusSection.Audio, at), null)!;
        int sync = Enumerable.Range(0, track.Devices.GetAudioEffectParameterCount(at)).First(i => track.Devices.GetAudioEffectParameterName(at, i) == "Sync");
        track.Devices.SetAudioEffectParameter(at, sync, 1);
        string synced = device.Knobs(0)[0].Name;
        ulong on = device.Swapped();
        track.Devices.SetAudioEffectParameter(at, sync, 0);
        yield return (on != 0 && device.Swapped() == 0, "device pages: a kept walk can tell that Sync changed its knobs");
        yield return (synced == "Div L" && device.Knobs(0)[0].Name == "Time L", "device pages: the Delay's first knob is the note value while Sync is on, the time while it is off");
    }

    private static int Lit(LedFrame f)
    {
        int n = 0;
        for (int y = LedFrame.Top; y <= LedFrame.Bottom; y++) for (int x = 0; x < LedFrame.W; x++) if (f[x, y] > 0) n++;
        return n;
    }

    // Half a second of a decaying tone, 48 kHz 16-bit mono.
    private static void WriteBurst(string path)
    {
        const int rate = 48000, n = rate / 2;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(i * 0.06) * Math.Exp(-i / 6000.0) * 30000));
    }

    private static IEnumerable<(bool, string)> Frame()
    {
        var f = new LedFrame();
        f.Line(0, 0, 127, 47, 15);
        f.Dot(10, 10, 4);
        f.Dot(10, 10, 2);   // max-blend: a dimmer layer never darkens
        yield return (f[0, 0] == 15 && f[127, 47] == 15 && f[10, 10] == 4, "led frame: lines reach both corners; dots blend to the brighter level");
        int end = f.Text("CUTOFF 1.2K", 0, 20, 9);
        yield return (end == 44 && LedFrame.TextWidth("CUTOFF 1.2K") == 43 && f[0, 21] == 9, "led frame: the 3 × 5 font is 4 dots a glyph");
        yield return (LedFrame.Normalize("Filter 1 Freq → −6 dB") == "FILTER 1 FREQ > -6 DB", "led frame: text is upper case with the font's own arrows and minus");
        var rle = f.Rle4();
        var back = LedFrame.FromRle4(rle);
        yield return (back is not null && back.Equals(f) && rle.Length < 600, $"led frame: RLE4 round-trips ({rle.Length} bytes for a line and a label)");
        yield return (LedFrame.FromRle4(rle.AsSpan(0, rle.Length - 1)) is null, "led frame: a short RLE4 stream is refused");
        var blank = new LedFrame();
        yield return (blank.Rle4().Length == LedFrame.W * LedFrame.H / 16, "led frame: a dark frame is 384 bytes");
        DisplayRenderer.Header(f, "Volt", "Main", "LP 890HZ", "FILTER 1 FREQ 890 HZ");
        yield return (f[1, 0] == 13 && f[2, 1] == 0, "led frame: the knob overlay is an inverted bar in the header");
    }

    private static IEnumerable<(bool, string)> EveryDevice()
    {
        string? dump = Environment.GetEnvironmentVariable("NOTA_DISPLAY_DUMP");
        if (dump is { Length: > 0 }) Directory.CreateDirectory(dump);
        var known = DevicePageCatalog.Known.Where(k => !k.TypeKey.StartsWith("rack:", StringComparison.Ordinal)).ToList();
        var unregistered = known.Where(k => DeviceDisplays.PagesOf(k.TypeKey).Count == 0).Select(k => k.TypeKey).ToList();
        yield return (unregistered.Count == 0, $"displays: every built-in device has its own pictures{(unregistered.Count > 0 ? " — missing: " + string.Join(", ", unregistered) : "")}");

        using var engine = new Nota.Engine.Engine();
        var misnamed = new List<string>();
        var threw = new List<string>();
        var dark = new List<string>();
        var still = new List<string>();
        int pagesDrawn = 0, used = 0, shows = 0;
        foreach (var (section, kind, key) in known)
        {
            var track = engine.Tracks.AddInstrument();
            int t = track.Id;
            DeviceAddress a;
            switch (section)
            {
                case FocusSection.Instrument: track.Devices.TrySetBuiltinInstrument(kind); a = DeviceAddress.Instrument(t); break;
                case FocusSection.Audio: a = new DeviceAddress(t, FocusSection.Audio, track.Devices.AddAudioEffectIndex(kind)); break;
                default: a = new DeviceAddress(t, FocusSection.Midi, track.Devices.AddMidiEffect(kind)); break;
            }
            var fd = FocusedDevice.Build(engine.Tracks, a, null);
            if (fd is null) continue;
            var registered = DeviceDisplays.PagesOf(key);
            for (int p = 0; p < fd.PageCount; p++)
            {
                string pageName = fd.PageName(p);
                if (p >= registered.Count || !string.Equals(registered[p].Page, pageName, StringComparison.OrdinalIgnoreCase))
                    misnamed.Add($"{key} page {p + 1} \"{pageName}\"");
                var page = DeviceDisplays.Find(key, p, pageName);
                if (page is null) continue;
                var knobs = fd.Knobs(p).Select(k => k.Target is null ? null : k.Name).ToArray();
                var ps = new DisplayParams(track, a);
                var state = new DisplayState();
                LedFrame Draw(double time, int turning)
                {
                    var f = new LedFrame();
                    state.NextFrame();
                    page.Draw(new DisplayContext(engine, track, a, ps, state, time, key, fd.DeviceName, p, pageName, knobs, turning), f);
                    _ = page.Readout?.Invoke(new DisplayContext(engine, track, a, ps, state, time, key, fd.DeviceName, p, pageName, knobs, turning));
                    return f;
                }
                LedFrame first;
                try { first = Draw(1.0, -1); }
                catch (Exception ex) { threw.Add($"{key}/{pageName}: {ex.GetType().Name} {ex.Message}"); continue; }
                pagesDrawn++;
                int lit = 0;
                for (int y = LedFrame.Top; y <= LedFrame.Bottom; y++)
                    for (int x = 0; x < LedFrame.W; x++) if (first[x, y] > 0) lit++;
                if (lit < 40) dark.Add($"{key}/{pageName} ({lit})");

                // Turn each knob of the page in turn: the picture must move for nearly every one (specs/163, SC-001).
                bool moved = false;
                for (int k = 0; k < knobs.Length; k++)
                {
                    if (fd.Target(p, k) is not { } tg) continue;
                    var old = Read(track.Devices, tg);
                    used++;
                    try
                    {
                        // The same Turning every time: a highlight alone must not pass.
                        var at = new[] { 0.02, 0.5, 0.98 }.Select(v => { Write(track.Devices, tg, v); return Draw(1.0, -1); }).ToArray();
                        if (Differs(at[0], at[1]) || Differs(at[0], at[2])) { moved = true; shows++; }
                    }
                    catch (Exception ex) { threw.Add($"{key}/{pageName} knob {k + 1}: {ex.GetType().Name} {ex.Message}"); }
                    Write(track.Devices, tg, old);
                }
                if (!moved && knobs.Any(n => n is not null)) still.Add($"{key}/{pageName}");

                if (dump is { Length: > 0 })
                {
                    var full = new LedFrame();
                    DisplayRenderer.Render(new DisplayContext(engine, track, a, ps, state, 1.0, key, DisplayRenderer.ShortName(fd.DeviceName), p, pageName, knobs, -1), full, null);
                    string stem = Path.Combine(dump, $"{key.Replace(':', '_')}__{p + 1}_{Safe(pageName)}");
                    File.WriteAllText(stem + ".txt", full.ToAscii());
                    File.WriteAllText(stem + ".rle", Convert.ToBase64String(full.Rle4()));   // the wire frame, for pictures
                }
            }
        }
        yield return (misnamed.Count == 0, $"displays: their pages match the controller's pages by name{(misnamed.Count > 0 ? " — " + string.Join("; ", misnamed.Take(10)) : "")}");
        yield return (threw.Count == 0, $"displays: every page draws on a fresh device ({pagesDrawn} pages){(threw.Count > 0 ? " — " + string.Join("; ", threw.Take(8)) : "")}");
        yield return (dark.Count == 0, $"displays: every page lights its graph area{(dark.Count > 0 ? " — dark: " + string.Join(", ", dark.Take(10)) : "")}");
        yield return (used > 700 && shows >= 0.9 * used, $"displays: at least nine knobs in ten move their picture ({shows} of {used})");
        yield return (still.Count == 0, $"displays: turning a page's knobs changes its picture{(still.Count > 0 ? " — still: " + string.Join(", ", still.Take(12)) : "")}");
    }

    // The graph area alone: the header names the knob anyway, and the strip shows every one.
    private static bool Differs(LedFrame a, LedFrame b)
    {
        int from = LedFrame.Top * LedFrame.W, to = (LedFrame.Bottom + 1) * LedFrame.W;
        return !a.Dots.AsSpan(from, to - from).SequenceEqual(b.Dots.AsSpan(from, to - from));
    }

    private static string Safe(string s) => new(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());

    private static double Read(Nota.Engine.DeviceChain devices, ControllerTarget t)
    {
        switch (t.Kind)
        {
            case ControllerTargetKind.PluginParam: return devices.GetPluginParameter(t.Device, t.Param);
            case ControllerTargetKind.DeviceParam:
            {
                float lo = devices.GetAudioEffectParameterMin(t.Device, t.Param), hi = devices.GetAudioEffectParameterMax(t.Device, t.Param);
                return hi > lo ? (devices.GetAudioEffectParameter(t.Device, t.Param) - lo) / (hi - lo) : 0;
            }
            case ControllerTargetKind.MidiDeviceParam:
            {
                float lo = devices.GetMidiEffectParameterMin(t.Device, t.Param), hi = devices.GetMidiEffectParameterMax(t.Device, t.Param);
                return hi > lo ? (devices.GetMidiEffectParameter(t.Device, t.Param) - lo) / (hi - lo) : 0;
            }
            default: return 0;
        }
    }

    private static void Write(Nota.Engine.DeviceChain devices, ControllerTarget t, double n)
    {
        switch (t.Kind)
        {
            case ControllerTargetKind.PluginParam: devices.SetPluginParameter(t.Device, t.Param, (float)n); break;
            case ControllerTargetKind.DeviceParam:
            {
                float lo = devices.GetAudioEffectParameterMin(t.Device, t.Param), hi = devices.GetAudioEffectParameterMax(t.Device, t.Param);
                devices.SetAudioEffectParameter(t.Device, t.Param, (float)(lo + n * (hi - lo)));
                break;
            }
            case ControllerTargetKind.MidiDeviceParam:
            {
                float lo = devices.GetMidiEffectParameterMin(t.Device, t.Param), hi = devices.GetMidiEffectParameterMax(t.Device, t.Param);
                devices.SetMidiEffectParameter(t.Device, t.Param, (float)(lo + n * (hi - lo)));
                break;
            }
        }
    }
}
