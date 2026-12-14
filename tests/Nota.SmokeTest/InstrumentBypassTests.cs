// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The instrument card's on/off switch (#148): device index -1 is the instrument. Off fades the
// instrument out over one block, releases its voices and then renders exact silence; the audio
// effects after it keep running (a reverb tail rings out), the MIDI effects before it and the
// effects' own switches are untouched; back on, it plays the next note. Survives duplicate and
// save / load; a project without the flag loads with the instrument on. MCP reaches it too.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class InstrumentBypassTests
{
    private const int Block = 512;

    private static float[] Render(Nota.Engine.Engine e, int blocks)
    {
        var all = new float[blocks * Block * 2];
        var b = new float[Block * 2];
        for (int i = 0; i < blocks; i++) { e.RenderOffline(b, Block, sampleRate: null); Array.Copy(b, 0, all, i * Block * 2, Block * 2); }
        return all;
    }
    private static double Peak(float[] st, int fromBlock = 0, int toBlock = -1)
    {
        int to = toBlock < 0 ? st.Length : toBlock * Block * 2;
        double p = 0;
        for (int i = fromBlock * Block * 2; i < to; i++) p = Math.Max(p, Math.Abs(st[i]));
        return p;
    }

    // Which tracks' instruments are off, in track order ("1" = off): "101", say.
    private static string Pattern(Nota.Engine.Engine e)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti)) sb.Append(e.Tracks.FindById(ti.Id)?.Devices.IsAudioEffectBypassed(-1) ?? false ? '1' : '0');
        return sb.ToString();
    }

    public static IEnumerable<(bool, string)> Run()
    {
        // ---- off / on with a held note ----------------------------------------------------
        using (var e = new Nota.Engine.Engine())
        {
            int t = e.Tracks.AddInstrument().Id;
            yield return (!(e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(-1) ?? false), "a new instrument is on");
            e.Midi.SendTrackNoteOn(t, 60, 0.8f);
            double on = Peak(Render(e, 8), 2);
            e.Tracks.FindById(t)?.Devices.SetAudioEffectBypassed(-1, true);
            yield return (e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(-1) ?? false, "the instrument's switch turns off (device index -1)");
            var off = Render(e, 6);
            // The first block fades out: it starts near the playing level and ends at zero.
            double head = 0, tail = Math.Abs(off[(Block - 1) * 2]) + Math.Abs(off[(Block - 1) * 2 + 1]);
            for (int i = 0; i < 64; i++) head = Math.Max(head, Math.Abs(off[i]));
            yield return (on > 0.01 && head > on * 0.2 && tail < on * 0.02, $"switching off fades the instrument out over one block (playing {on:F3}, start {head:F3}, end {tail:F5})");
            yield return (Peak(off, 1) == 0.0, $"once off, the instrument renders exact silence (peak {Peak(off, 1):E1})");
            e.Tracks.FindById(t)?.Devices.SetAudioEffectBypassed(-1, false);
            double held = Peak(Render(e, 4));
            yield return (held == 0.0, $"back on, the note held across the switch stays released (peak {held:E1})");
            e.Midi.SendTrackNoteOff(t, 60);
            e.Midi.SendTrackNoteOn(t, 64, 0.8f);
            double again = Peak(Render(e, 6), 2);
            yield return (again > 0.01, $"back on, the next note sounds (peak {again:F3})");
            e.Midi.SendTrackNoteOff(t, 64);
        }

        // ---- the effects after it keep running, and keep their own switches ---------------
        using (var e = new Nota.Engine.Engine())
        {
            int t = e.Tracks.AddInstrument().Id;
            int rv = e.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(2) ?? -1;   // Reverb
            int arp = e.Tracks.FindById(t)?.Devices.AddMidiEffect(0) ?? -1;
            e.Midi.SendTrackNoteOn(t, 60, 0.8f);
            Render(e, 40);
            e.Tracks.FindById(t)?.Devices.SetAudioEffectBypassed(-1, true);
            var off = Render(e, 12);
            yield return (Peak(off, 4, 12) > 1e-4, $"a reverb after the instrument rings out after it is switched off (peak {Peak(off, 4, 12):E1})");
            yield return (rv >= 0 && !(e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(rv) ?? false) && (arp < 0 || !(e.Tracks.FindById(t)?.Devices.IsMidiEffectBypassed(arp) ?? false)),
                "switching the instrument off leaves the effects' own switches alone");
            e.Tracks.FindById(t)?.Devices.SetAudioEffectBypassed(rv, true);
            yield return ((e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(-1) ?? false) && (e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(rv) ?? false), "an effect's switch and the instrument's are separate");
            e.Midi.SendTrackNoteOff(t, 60);
        }

        // ---- clip playback ---------------------------------------------------------------
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            int t = e.Tracks.AddInstrument().Id;
            e.Tracks.FindById(t)!.Clips.AddMidi(0.0, 8.0);
            e.Tracks.FindById(t)!.Clips.SetNotes(0, new[] { new Nota.Engine.MidiNote(60, 0.0, 4.0, 0.8f), new Nota.Engine.MidiNote(64, 2.0, 4.0, 0.8f) });
            e.Tracks.FindById(t)?.Devices.SetAudioEffectBypassed(-1, true);
            e.Transport.Seek(0); e.Transport.Play();
            double p = Peak(Render(e, 300));
            e.Transport.Stop();
            yield return (p == 0.0, $"an instrument that is off stays silent while its clip plays (peak {p:E1})");
        }

        // ---- duplicate, save / load, older projects --------------------------------------
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-instoff-" + Guid.NewGuid().ToString("N") + ".nota");
        var transport = new TransportState(120.0, 1.0, false, false);
        string saved = "";
        try
        {
            using (var src = new Nota.Engine.Engine())
            {
                int a = src.Tracks.AddInstrument().Id;
                int b = src.Tracks.AddInstrument().Id;
                src.Tracks.FindById(a)?.Devices.SetAudioEffectBypassed(-1, true);
                int dup = src.Tracks.Duplicate(src.Tracks.FindById(a)!)?.Id ?? -1;
                yield return (dup > 0 && (src.Tracks.FindById(dup)?.Devices.IsAudioEffectBypassed(-1) ?? false) && !(src.Tracks.FindById(b)?.Devices.IsAudioEffectBypassed(-1) ?? false), "a duplicated track keeps its instrument off");
                saved = Pattern(src);
                ProjectService.Save(ProjectService.Capture(src.Project(), transport, new List<string>()), dir, src.Audio);
            }
            using (var dst = new Nota.Engine.Engine())
            {
                var warn = ProjectService.Apply(ProjectService.Load(dir), dst.Project(), dir);
                string loaded = Pattern(dst);
                yield return (warn.Count == 0 && saved.Length == 3 && saved.Contains('1') && saved.Contains('0') && loaded == saved,
                    $"save / load keeps which instruments are off (saved {saved}, loaded {loaded}, warnings {warn.Count})");
            }
            // A project written before the switch existed has no flag: its instruments load on.
            string manifest = Path.Combine(dir, ProjectService.ManifestName);
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
            int stripped = 0;
            foreach (var tr in root["tracks"]!.AsArray())
                if (tr?["instrument"] is System.Text.Json.Nodes.JsonObject inst && inst.Remove("bypassed")) stripped++;
            File.WriteAllText(manifest, root.ToJsonString());
            using (var dst = new Nota.Engine.Engine())
            {
                var warn = ProjectService.Apply(ProjectService.Load(dir), dst.Project(), dir);
                int a = dst.Tracks.TryGetSnapshot(0, out var ta) ? ta.Id : -1;
                yield return (stripped == 3 && warn.Count == 0 && a > 0 && !(dst.Tracks.FindById(a)?.Devices.IsAudioEffectBypassed(-1) ?? false),
                    $"a project without the flag loads with its instruments on (stripped {stripped})");
            }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // ---- MCP ---------------------------------------------------------------------------
        using (var e = new Nota.Engine.Engine())
        {
            int t = e.Tracks.AddInstrument().Id;
            var dev = new Nota.Mcp.Tools.DeviceTools(e.Tracks, e.Mixer, e.History, new SyncDispatch(), new NoRefresh());
            var proj = new Nota.Mcp.Tools.ProjectTools(e.Tracks, e.Transport, e.History, new SyncDispatch(), new NoRefresh());
            dev.SetDeviceBypass(t, -1, true).GetAwaiter().GetResult();
            var ov = proj.GetOverview().GetAwaiter().GetResult();
            yield return ((e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(-1) ?? false) && ov.Tracks.Length == 1 && ov.Tracks[0].InstrumentOff,
                "MCP set_device_bypass with device index -1 turns the instrument off, and get_overview shows it");
        }
    }
}
