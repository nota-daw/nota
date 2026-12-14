// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MIDI Effect Rack (specs/040, US4): notes routed by key, velocity and select zones through
// chains of MIDI effects, merged into the instrument — routing, no stuck notes under edits,
// and persistence (blob, undo, copies).
// The rig: a Pentad track whose MIDI chain is [MIDI Effect Rack, Nota Velocity]. What reaches
// the instrument is read from Pentad's held keys; Nota Velocity reports the last note-on's
// velocity and counts the note-ons that pass it.
// Runs with the other rack sections: `dotnet run --project tests/Nota.SmokeTest -- --racks`.

using System.Globalization;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MidiRackTests
{
    private const int RackKind = 6, VelocityKind = 4, ArpKind = 0, ChordKind = 1;
    private const int Rate = 48000, Block = 256;

    /// <summary>The smoke-test sections, in run order.</summary>
    public static IEnumerable<(string title, Func<IEnumerable<(bool ok, string label)>> run)> Sections()
    {
        yield return ("racks: midi rack routing", Routing);
        yield return ("racks: midi rack no stuck notes", NoStuckNotes);
        yield return ("racks: midi rack persistence", Persistence);
        yield return ("racks: midi rack MCP", Mcp);
    }

    private sealed class Rig : IDisposable
    {
        public readonly Nota.Engine.Engine E = new();
        public readonly Track T;
        public const int Mi = 0, Vel = 1;
        public readonly MidiEffectRack Rack;
        private readonly float[] _buf = new float[Block * 2];

        public Rig()
        {
            T = E.Tracks.AddInstrument(InstrumentKind.Pentad);
            T.Devices.AddMidiEffect(RackKind);
            T.Devices.AddMidiEffect(VelocityKind);
            Rack = T.Devices.MidiRackAt(Mi);
        }

        public void Render(int blocks = 2) { for (int i = 0; i < blocks; i++) E.RenderOffline(_buf, Block, Rate); }

        public string Held()
        {
            var n = new int[32];
            int k = T.ReadHeldNotes(n);
            return string.Join(",", n.Take(Math.Max(0, k)).OrderBy(x => x));
        }

        public int NoteOns()
        {
            var s = new float[25];
            return T.Devices.ReadMidiEffectScope(Vel, s) == 25 ? (int)s[24] : -1;
        }

        public string Play(int pitch, float vel = 0.8f)
        {
            E.Midi.NoteOn(T, pitch, vel);
            Render();
            string held = Held();
            E.Midi.NoteOff(T, pitch);
            Render(4);
            return held;
        }

        public void Dispose() => E.Dispose();
    }

    private static IEnumerable<(bool, string)> Routing()
    {
        using var r = new Rig();
        var t = r.T; var rack = r.Rack;
        const int mi = Rig.Mi;
        yield return (t.Devices.GetMidiEffectKind(mi) == RackKind && rack.ChainCount == 1, "a new MIDI Effect Rack has one empty chain");
        rack.AddChain();
        rack.SetChainZone(0, 60, 127, 0, 127);
        rack.SetChainZone(1, 0, 59, 0, 127);
        rack.SetChainTranspose(0, 12);
        yield return (r.Play(72) == "84" && r.Play(48) == "48", "a note goes to the chain whose key zone holds it (C5 → +12 on the upper chain, C3 untouched)");
        yield return (r.Held() == "", "a transposed note ends on its transposed pitch");

        rack.SetChainVelocityScale(0, 0.5f);
        r.Play(72, 100 / 127f);
        int half = t.Devices.GetMidiEffectLastIn(Rig.Vel);
        rack.SetChainVelocityScale(0, 0f);
        string silent = r.Play(72);
        rack.SetChainVelocityScale(0, 1f);
        yield return (Math.Abs(half - 50) <= 1 && silent == "", $"Volume scales velocity (100 → {half} at 50 %) and 0 % sends nothing ({(silent == "" ? "silent" : silent)})");

        rack.SetChainMute(0, true);
        string thru = r.Play(72);
        rack.Thru = false;
        string dropped = r.Play(72);
        rack.SetChainMute(0, false);
        yield return (thru == "72" && dropped == "", $"a note no chain takes passes through, or not with pass-through off ({thru} / {(dropped == "" ? "dropped" : dropped)})");
        rack.Thru = true;

        rack.SetChainSolo(1, true);
        yield return (r.Play(72) == "72" && r.Play(48) == "48", "solo: only the soloed chain takes notes (the rest pass through)");
        rack.SetChainSolo(1, false);

        rack.SetChainZone(0, 60, 127, 110, 127);
        rack.Thru = false;
        string soft = r.Play(72, 100 / 127f), hard = r.Play(72, 120 / 127f);
        yield return (soft == "" && hard == "84", $"a velocity zone takes only hard hits (vel 100: {(soft == "" ? "none" : soft)}, vel 120: {hard})");
        rack.Thru = true;

        // Select mode: the selector picks the chain whose select range holds it.
        rack.SetChainZone(0, 0, 127, 0, 127);
        rack.SetChainZone(1, 0, 127, 0, 127);
        rack.SetChainTranspose(1, -12);
        rack.SetChainSelect(0, 0, 63);
        rack.SetChainSelect(1, 64, 127);
        rack.Mode = 2;
        rack.Selector = 0.2f;
        string low = r.Play(60);
        rack.Selector = 0.8f;
        string high = r.Play(60);
        yield return (rack.Mode == 2 && low == "72" && high == "48", $"Select mode: the selector picks the chain ({low} at 25, {high} at 102)");
        rack.Mode = 1;
        yield return (rack.Mode == 2, "a MIDI Effect Rack has no Serial mode");
        rack.Mode = 0;

        // Merge: two chains sending one pitch play it once.
        rack.SetChainTranspose(0, 0);
        rack.SetChainTranspose(1, 0);
        int before = r.NoteOns();
        r.Play(64);
        int merged = r.NoteOns() - before;
        rack.Merge = false;
        before = r.NoteOns();
        r.Play(64);
        int both = r.NoteOns() - before;
        rack.Merge = true;
        yield return (merged == 1 && both == 2 && r.Held() == "", $"merge duplicate notes: one note-on with merge, {both} without, none left");

        // A chain's MIDI effects run on its notes: a Chord on the lower chain stacks its notes.
        rack.SetChainZone(0, 60, 127, 0, 127);
        rack.SetChainZone(1, 0, 59, 0, 127);
        int chord = rack.AddChainDevice(1, ChordKind);
        for (int p = 0; p < rack.GetChainDeviceParameterCount(1, chord); p++)
            if (rack.GetChainDeviceParameterName(1, chord, p) == "Strum") rack.SetChainDeviceParameter(1, chord, p, 0f); // all at once
        string stacked = r.Play(48), plain = r.Play(72);
        yield return (chord == 0 && stacked.Split(',').Length > 1 && plain == "72",
            $"a chain's MIDI effects shape only its notes (C3 → {stacked}, C5 → {plain})");
        t.Devices.SetMidiEffectBypassed(mi, true);
        yield return (r.Play(48) == "48", "a bypassed rack passes notes straight through");
        t.Devices.SetMidiEffectBypassed(mi, false);

        // Bypass switched while notes sound: what the chains sent ends, and so does a note held
        // through the bypass once the rack is back on.
        rack.SetChainTranspose(0, 12);
        r.E.Midi.NoteOn(t, 72, 0.8f);
        r.Render();
        string sounding = r.Held();
        t.Devices.SetMidiEffectBypassed(mi, true);
        r.Render();
        r.E.Midi.NoteOff(t, 72);
        r.Render(4);
        string afterOff = r.Held();
        r.E.Midi.NoteOn(t, 72, 0.8f);
        r.Render();
        t.Devices.SetMidiEffectBypassed(mi, false);
        r.Render();
        r.E.Midi.NoteOff(t, 72);
        r.Render(4);
        yield return (sounding.Contains("84") && afterOff == "" && r.Held() == "",
            $"switching bypass with notes held leaves none hanging ({sounding} → {(afterOff == "" ? "none" : afterOff)} / {(r.Held() == "" ? "none" : r.Held())})");

        // A key struck again within one block keeps sounding, then ends.
        r.E.Midi.NoteOn(t, 72, 0.8f);
        r.Render();
        r.E.Midi.NoteOff(t, 72);
        r.E.Midi.NoteOn(t, 72, 0.8f);
        r.Render();
        string again = r.Held();
        r.E.Midi.NoteOff(t, 72);
        r.Render(4);
        yield return (again != "" && r.Held() == "", $"a key struck again in the same block keeps its route ({again}, then {(r.Held() == "" ? "none" : r.Held())})");
        rack.SetChainTranspose(0, 0);
    }

    private static IEnumerable<(bool, string)> NoStuckNotes()
    {
        using var r = new Rig();
        var t = r.T; var rack = r.Rack;
        rack.AddChain();
        rack.AddChain();
        rack.AddChainDevice(0, ChordKind);
        rack.AddChainDevice(1, ArpKind);
        var rng = new Random(4040);
        var down = new HashSet<int>();
        int edits = 0;
        for (int step = 0; step < 1000; step++)
        {
            int p = 36 + rng.Next(48);
            if (down.Contains(p)) { r.E.Midi.NoteOff(t, p); down.Remove(p); }
            else { r.E.Midi.NoteOn(t, p, (float)rng.NextDouble()); down.Add(p); }
            if (rng.Next(10) == 0)
            {
                int c = rng.Next(rack.ChainCount);
                switch (rng.Next(7))
                {
                    case 0: { int lo = rng.Next(100); rack.SetChainZone(c, lo, lo + rng.Next(27), rng.Next(60), 127); break; }
                    case 1: rack.Mode = rng.Next(2) * 2; break;
                    case 2: rack.SetChainMute(c, rng.Next(2) == 0); break;
                    case 3: rack.SetChainTranspose(c, rng.Next(25) - 12); break;
                    case 4: rack.Selector = (float)rng.NextDouble(); break;
                    case 5: if (rack.ChainCount > 1) rack.RemoveChain(c); else rack.AddChain(); break;
                    default: rack.AddChain(); break;
                }
                edits++;
            }
            r.Render(1);
        }
        foreach (int p in down) r.E.Midi.NoteOff(t, p);
        r.Render(Rate / Block); // a second for releases and the Arp to stop
        string left = r.Held();
        yield return (left == "", $"1000 random notes under {edits} zone / mode / mute / transpose / chain edits leave no note hanging ({(left == "" ? "none" : left)})");
    }

    private static string Dump(Track t, int mi)
    {
        var rack = t.Devices.MidiRackAt(mi);
        var s = new System.Text.StringBuilder();
        string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        int n = rack.ChainCount;
        s.Append($"mode {rack.Mode} sel {F(rack.Selector)} merge {rack.Merge} thru {rack.Thru} chains {n}\n");
        for (int c = 0; c < n; c++)
        {
            rack.GetChainZone(c, out int kl, out int kh, out int vl, out int vh);
            rack.GetChainSelectRange(c, out int sl, out int sh);
            s.Append($" {c} '{rack.GetChainName(c)}' {kl}-{kh}/{vl}-{vh} sel {sl}-{sh} tr {rack.GetChainTranspose(c)} vs {F(rack.GetChainVelocityScale(c))} m {rack.IsChainMuted(c)} s {rack.IsChainSoloed(c)}\n");
            for (int d = 0; d < rack.GetChainDeviceCount(c); d++)
            {
                s.Append($"   dev {rack.GetChainDeviceKind(c, d)} byp {rack.IsChainDeviceBypassed(c, d)}");
                for (int p = 0; p < rack.GetChainDeviceParameterCount(c, d); p++) s.Append(' ').Append(F(rack.GetChainDeviceParameter(c, d, p)));
                s.Append('\n');
            }
        }
        for (int m = 0; m < 8; m++) s.Append($" macro {m} '{rack.GetMacroName(m)}' {F(rack.GetMacro(m))}\n");
        for (int i = 0; i < rack.MappingCount; i++)
        {
            rack.GetMappingInfo(i, out int mm, out int ch, out int dv, out int pp, out float lo, out float hi, out int cv);
            s.Append($" map {mm} c{ch} d{dv} p{pp} {F(lo)}..{F(hi)} curve {cv}\n");
        }
        return s.ToString();
    }

    // A rack with a bit of everything, for the round trips.
    private static void Furnish(Track t, int mi)
    {
        var rack = t.Devices.MidiRackAt(mi);
        rack.AddChain();
        rack.SetChainName(0, "Arp lead");
        rack.SetChainZone(0, 60, 127, 0, 127);
        rack.SetChainZone(1, 0, 59, 10, 120);
        rack.SetChainSelect(1, 64, 127);
        rack.SetChainTranspose(1, -7);
        rack.SetChainVelocityScale(1, 0.75f);
        rack.SetChainSolo(0, true);
        int arp = rack.AddChainDevice(0, ArpKind);
        rack.SetChainDeviceParameter(0, arp, 3, 0.4f);
        rack.AddChainDevice(1, ChordKind);
        rack.SetChainDeviceBypassed(1, 0, true);
        rack.Mode = 2;
        rack.Selector = 0.7f;
        rack.Merge = false;
        rack.SetMacroName(0, "Rate");
        rack.SetMacro(0, 0.3f);
        int m = rack.AddMacroMapping(0, 0, arp, 0, 0.2f, 0.9f);
        rack.SetMappingCurve(m, 1);
        rack.AddMacroMapping(1, 0, -3, 0, 0f, 1f); // the selector
    }

    private static IEnumerable<(bool, string)> Persistence()
    {
        using var e = new Nota.Engine.Engine();
        var samples = new SampleProvenance(e.Tracks);
        var t = e.Tracks.AddInstrument(InstrumentKind.Pentad);
        int mi = t.Devices.AddMidiEffect(RackKind);
        var rack = t.Devices.MidiRackAt(mi);
        Furnish(t, mi);
        string want = Dump(t, mi);

        byte[] blob = t.Devices.GetMidiEffectState(mi);
        var t2 = e.Tracks.AddInstrument(InstrumentKind.Pentad);
        int mi2 = t2.Devices.AddMidiEffect(RackKind);
        bool set = t2.Devices.SetMidiEffectState(mi2, blob, false);
        string got = Dump(t2, mi2);
        yield return (blob.Length > 0 && set && got == want, "the state blob carries every chain, device, zone, macro and output setting" + (got == want ? "" : $"\n--- want\n{want}--- got\n{got}"));

        var dupTrack = e.Tracks.Duplicate(t);
        yield return (dupTrack is not null && Dump(dupTrack, 0) == want, "duplicating the track copies the rack");

        t.Devices.CopyMidiEffect(mi);
        int pasted = t2.Devices.PasteMidiEffect(-1);
        yield return (pasted >= 0 && Dump(t2, pasted) == want, "copy / paste of the rack keeps it all");

        int chains = rack.ChainCount;
        rack.AddChain();
        bool added = rack.ChainCount == chains + 1;
        e.History.Undo();
        bool undone = Dump(t, mi) == want;
        e.History.Redo();
        yield return (added && undone && rack.ChainCount == chains + 1, "adding a chain is one undo step");
        e.History.Undo();

        rack.AddChainDevice(1, ArpKind);
        e.History.Undo();
        string afterDev = Dump(t, mi);
        rack.SetChainName(1, "Chords");
        e.History.Undo();
        string afterName = Dump(t, mi);
        rack.SetMappingCurve(0, 3);
        e.History.Undo();
        string afterCurve = Dump(t, mi);
        string bad = afterDev != want ? $"device\n{want}---\n{afterDev}" : afterName != want ? $"name\n{afterName}" : afterCurve != want ? $"curve\n{afterCurve}" : "";
        yield return (bad == "", "device, name and curve edits each undo back to where they were" + (bad == "" ? "" : $" — differs after {bad}"));

        // Project save → reopen, and a user preset save → load on another track.
        string dir = Path.Combine(Path.GetTempPath(), $"nota-midirack-{Guid.NewGuid():N}");
        try
        {
            var transport = new TransportState(120.0, 1.0, false, false);
            ProjectService.Save(ProjectService.Capture(e.Project(samples), transport, new List<string>()), dir, e.Audio);
            using var dst = new Nota.Engine.Engine();
            var warn = ProjectService.Apply(ProjectService.Load(dir), dst.Project(), dir);
            Track? lt = null;
            for (int i = 0; i < dst.Tracks.Count && lt is null; i++)
            {
                if (dst.Tracks.At(i) is { } tr && tr.Devices.MidiEffectCount > 0 && tr.Devices.GetMidiEffectKind(0) == RackKind) lt = tr;
            }
            yield return (warn.Count == 0 && lt is not null && Dump(lt, 0) == want, $"the rack survives a project save and reopen ({warn.Count} warnings)");

            var preset = PresetService.CaptureMidiEffect(t, mi, "Split arp");
            var pt = e.Tracks.AddInstrument(InstrumentKind.Pentad);
            string err = preset is null ? "no preset" : PresetService.Apply(preset, e.Tracks, e.History, samples, pt);
            yield return (err == "" && Dump(pt, 0) == want, "a rack preset brings back the whole rack" + (err == "" ? "" : $" ({err})"));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }

        for (int i = 0; i < 20; i++) rack.AddChain();
        yield return (rack.ChainCount == 16 && rack.AddChain() < 0, "a MIDI Effect Rack holds up to 16 chains");
    }

    // The quickstart's MCP walkthrough: an arp above C3, chords below, accents on hard hits.
    private static IEnumerable<(bool, string)> Mcp()
    {
        using var r = new Rig();
        var e = r.E;
        var t = r.T;
        var fx = new Nota.Mcp.Tools.MidiFxTools(e.Tracks, e.Transport, e.Mixer, e.History, new SyncDispatch(), new NoRefresh());
        var rackTools = new Nota.Mcp.Tools.MidiRackTools(e.Tracks, e.History, new SyncDispatch(), new NoRefresh());
        yield return (fx.ListMidiFxKinds().Any(k => k.Kind == RackKind), "list_midi_fx_kinds lists the MIDI Effect Rack");
        int mi = Rig.Mi;
        rackTools.AddChain(t.Id, mi, "Chords").Wait();
        rackTools.AddChain(t.Id, mi, "Accents").Wait();
        rackTools.SetChainName(t.Id, mi, 0, "Arp lead").Wait();
        rackTools.SetChainZone(t.Id, mi, 0, keyLo: "C3").Wait();
        rackTools.SetChainZone(t.Id, mi, 1, keyHi: "B2").Wait();
        rackTools.SetChainZone(t.Id, mi, 2, velLo: 110).Wait();
        rackTools.SetChainMix(t.Id, mi, 0, transpose: 12).Wait();
        rackTools.SetChainMix(t.Id, mi, 1, transpose: -12).Wait();
        rackTools.SetChainMix(t.Id, mi, 2, transpose: 7).Wait();
        rackTools.SetOutput(t.Id, mi, merge: false).Wait();
        var snap = rackTools.GetMidiRack(t.Id, mi).Result;
        yield return (snap.Chains.Length == 3 && snap.Chains[0].KeyLo == 48 && snap.Chains[1].KeyHi == 47 && snap.Chains[2].VelLo == 110 && !snap.Merge,
            "zones by note name and output switches land (C3 = 48)");
        string low = r.Play(36), mid = r.Play(64), hard = r.Play(64, 120 / 127f);
        yield return (low == "24" && mid == "76" && hard == "71,76", $"notes follow the zones (C2 → {low}, E4 → {mid}, a hard E4 → {hard})");
        rackTools.SetMode(t.Id, mi, "select").Wait();
        rackTools.SetChainZone(t.Id, mi, 0, selLo: 0, selHi: 63).Wait();
        rackTools.SetSelector(t.Id, mi, 100).Wait();
        string sel = r.Play(64);
        yield return (rackTools.GetMidiRack(t.Id, mi).Result.Mode == "select" && sel == "64", $"Select mode with the selector outside the chain's range passes the note through ({sel})");
        int map = rackTools.AddMapping(t.Id, mi, 0, 0, -3, 0, 0f, 1f).Result;
        rackTools.SetMacro(t.Id, mi, 0, value: 0.2f, name: "Section").Wait();
        var macros = rackTools.GetMacros(t.Id, mi).Result;
        yield return (map >= 0 && macros[0].Name == "Section" && macros[0].Targets == 1 && Math.Abs(rackTools.GetMidiRack(t.Id, mi).Result.Selector - 25) <= 1,
            "a macro mapped to the selector drives it");

        // Value edits over MCP keep a held note sounding.
        e.Midi.NoteOn(t, 72, 0.8f);
        r.Render();
        string heldBefore = r.Held();
        rackTools.SetSelector(t.Id, mi, 30).Wait();
        rackTools.SetMacro(t.Id, mi, 3, value: 0.3f).Wait();
        rackTools.SetChainMix(t.Id, mi, 2, velScale: 1.2f).Wait();
        r.Render();
        string heldAfter = r.Held();
        e.Midi.NoteOff(t, 72);
        r.Render(4);
        yield return (heldBefore != "" && heldAfter == heldBefore && r.Held() == "",
            $"selector, macro and mix edits over MCP leave held notes playing ({heldBefore} → {(heldAfter == "" ? "cut" : heldAfter)})");

        // In-place edits over MCP undo one call at a time.
        var rack = r.Rack;
        int tr = rack.GetChainTranspose(0), mode = rack.Mode;
        float macro = rack.GetMacro(3);
        rackTools.SetChainMix(t.Id, mi, 0, transpose: tr + 5).Wait();
        rackTools.SetMode(t.Id, mi, mode == 2 ? "parallel" : "select").Wait();
        rackTools.SetMacro(t.Id, mi, 3, value: macro > 0.5f ? 0.1f : 0.9f).Wait();
        bool changed = rack.GetChainTranspose(0) == tr + 5 && rack.Mode != mode;
        e.History.Undo();
        bool macroBack = Math.Abs(rack.GetMacro(3) - macro) < 1e-4;
        e.History.Undo();
        bool modeBack = rack.Mode == mode && rack.GetChainTranspose(0) == tr + 5;
        e.History.Undo();
        yield return (changed && macroBack && modeBack && rack.GetChainTranspose(0) == tr,
            "set_midi_rack_chain_mix / _mode / _macro each undo as one step");
    }
}
