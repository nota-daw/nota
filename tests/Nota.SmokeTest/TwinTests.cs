// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Twin (instrument kind 18, specs/055): identity, the A/B param table (both parts, both
// sides, the matrix), project state — round trip, an older shorter blob, a foreign blob — clone
// and replace; the voice (US1): Init level against Volt, pitch, the 12-voice pool and stealing,
// Unison and Mono, the voice cap, both filters' modes and self-oscillation, bounded extremes,
// and block-size independence (a clip renders the same at any block size); the factory presets;
// the morph (US2): exact endpoints, equal sides are silent, a sweep adds no jump of its own;
// expression (US3): per-note pressure and bend move only their note, channel pressure moves all,
// the pad's three axes, MPE support; the matrix (US4): the app's tables match the engine's, a
// zero-depth route is silent, depth morphs with the sides, a per-note source on the Morph moves
// only its note, adding into a full matrix fails, route edits undo in one step; the effects
// (US5): the section switch bypasses exactly, each effect is heard, a synced delay follows the
// tempo, a reverb tail rings past the note; the sequencer (US8): edits undo in one step, steps
// land on the grid at any tempo and block size, a stop releases, step record, transpose, the
// arpeggiator, patterns in the state and "To clip"; Split / Layer (US9): key routing, the voice
// share, both parts in Layer, a layout change releases.

using System.IO;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Samples;
using Nota.Application.Twin;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TwinTests
{
    private const int Sr = 48000;
    private static readonly HashSet<string> ShapeLeaves = new()
    {
        "fenvdcurve", "fenvrcurve", "fenvexp", "aenvdcurve", "aenvrcurve", "aenvexp", "menvdcurve", "menvrcurve", "menvexp",
    };
    private const int Params = 1001; // globals 21 + 2 parts × (part 144 + 2 sides × 173)

    private static Track AddTwin(Nota.Engine.Engine e) => e.Tracks.AddInstrument(InstrumentKind.Twin);

    private static InstrumentEdit Edit(Track track) => track.Devices.EditInstrument();

    private static int Pi(Track t, string id)
    {
        int n = t.Devices.GetPluginParameterCount(-1);
        for (int i = 0; i < n; i++) if (t.Devices.GetPluginParameterId(-1, i) == id) return i;
        return -1;
    }
    private static float G(Track t, string id) => t.Devices.GetPluginParameter(-1, Pi(t, id));
    private static void P(Track t, string id, float v) => t.Devices.SetPluginParameter(-1, Pi(t, id), v);

    private static double Rms(float[] st, int from = 0)
    {
        double s = 0;
        for (int i = from * 2; i < st.Length; i++) s += st[i] * (double)st[i];
        return Math.Sqrt(s / Math.Max(1, st.Length - from * 2));
    }
    private static double Db(double x) => 20 * Math.Log10(Math.Max(x, 1e-12));
    private static double Peak(float[] st) { double p = 0; foreach (var v in st) p = Math.Max(p, Math.Abs(v)); return p; }
    // Energy at one frequency (Goertzel), mono sum.
    private static double At(float[] st, double hz, int from = 0)
    {
        double w = 2 * Math.PI * hz / Sr, c = 2 * Math.Cos(w), s1 = 0, s2 = 0;
        for (int i = from * 2; i < st.Length; i += 2) { double s0 = (st[i] + st[i + 1]) * 0.5 + c * s1 - s2; s2 = s1; s1 = s0; }
        return Math.Sqrt(Math.Max(0, s1 * s1 + s2 * s2 - c * s1 * s2));
    }

    // A fresh engine with one instrument track (Twin by default), notes held live, `frames` rendered.
    private static (float[] Out, int Voices) Hold(int[] notes, int frames, Action<Nota.Engine.Engine, Track>? setup = null, bool volt = false)
    {
        using var e = new Nota.Engine.Engine();
        var t = volt ? e.Tracks.AddInstrument(InstrumentKind.VoltSynth) : AddTwin(e);
        setup?.Invoke(e, t);
        Render(e, 512);
        foreach (var n in notes) e.Midi.NoteOn(t, n, 0.8f);
        var o = Render(e, frames);
        return (o, t.ActiveVoiceCount);
    }

    // A clip-driven render (transport rolling) at a given block size, after an optional setup.
    private static float[] Play(int block, int frames, Action<Nota.Engine.Engine, Track>? setup = null)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var t = AddTwin(e);
        if (setup is not null) setup(e, t);
        else
        {
            P(t, "lo.a.o2level", 0.7f); P(t, "lo.a.o1bal", 0.5f); P(t, "lo.a.route", 0.4f); P(t, "lo.a.drift", 0.8f);
            t.Clips.AddMidi(0.0, 8.0);
            t.Clips.SetNotes(0, new[] { new MidiNote(48, 0.0, 1.5, 0.8f), new MidiNote(55, 0.25, 1.0, 0.6f), new MidiNote(64, 1.0, 2.0, 0.9f), new MidiNote(43, 2.0, 1.0, 0.7f) });
        }
        var outv = new float[frames * 2];
        var tmp = new float[block * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int done = 0; done < frames;) { int m = Math.Min(block, frames - done); e.RenderOffline(tmp, m, Sr); Array.Copy(tmp, 0, outv, done * 2, m * 2); done += m; }
        e.Transport.Stop();
        return outv;
    }

    // A two-sided patch: A dark and slow, B bright and plucked, differing in stepped params too.
    private static void TwoSided(Nota.Engine.Engine _, Track t)
    {
        foreach (var (id, a, b) in new[] { ("ldcut", 0.35f, 0.8f), ("o1wave", 0.5f, 1f), ("o2level", 0f, 0.6f), ("o2coarse", 0.5f, 0.75f),
                     ("aenva", 0.6f, 0.1f), ("aenvs", 1f, 0.3f), ("ldres", 0.1f, 0.5f), ("ldslope", 1f, 0f), ("sync", 0f, 1f), ("mmmode", 0f, 0.7f) })
        {
            P(t, "lo.a." + id, a);
            P(t, "lo.b." + id, b);
        }
    }
    // Copy one side of the Lower part onto the other.
    private static void CopySide(Track t, char from, char to)
    {
        int n = t.Devices.GetPluginParameterCount(-1);
        for (int i = 0; i < n; i++)
        {
            string id = t.Devices.GetPluginParameterId(-1, i);
            if (id.StartsWith($"lo.{to}.")) P(t, id, G(t, $"lo.{from}." + id[5..]));
        }
    }
    private static float[] Chord(Action<Nota.Engine.Engine, Track> setup, int frames = Sr * 2, Action<Nota.Engine.Engine, Track, int>? perBlock = null)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var t = AddTwin(e);
        setup(e, t);
        t.Clips.AddMidi(0.0, 8.0);
        t.Clips.SetNotes(0, new[] { 48, 55, 60, 64 }.Select(n => new MidiNote(n, 0, 3.5, 0.8f)).ToArray());
        var outv = new float[frames * 2];
        var tmp = new float[128 * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int done = 0, blk = 0; done < frames; blk++)
        {
            perBlock?.Invoke(e, t, blk);
            int m = Math.Min(128, frames - done);
            e.RenderOffline(tmp, m, Sr);
            Array.Copy(tmp, 0, outv, done * 2, m * 2);
            done += m;
        }
        return outv;
    }
    private static double MaxStep(float[] st, int from, int to)
    {
        double d = 0;
        for (int i = Math.Max(1, from); i < to; i++) d = Math.Max(d, Math.Max(Math.Abs(st[2 * i] - st[2 * i - 2]), Math.Abs(st[2 * i + 1] - st[2 * i - 1])));
        return d;
    }

    private static float[] Render(Nota.Engine.Engine e, int frames, int block = 512)
    {
        var all = new float[frames * 2];
        var b = new float[block * 2];
        for (int done = 0; done < frames;)
        {
            int m = Math.Min(block, frames - done);
            e.RenderOffline(b, m, Sr);
            Array.Copy(b, 0, all, done * 2, m * 2);
            done += m;
        }
        return all;
    }

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var t = AddTwin(e);
        yield return (t.Id > 0 && t.Devices.InstrumentKind == 18, "AddTwin adds a kind 18 instrument");
        yield return (t.Devices.GetAudioEffectName(-1) == "Nota Twin", $"instrument is Nota Twin (got '{t.Devices.GetAudioEffectName(-1)}')");
        yield return (InstrumentView.Index(t.Devices) >= 0 && !InstrumentView.IsMini(t.Devices), "Nota Twin has an S / L view param and opens as L");

        int n = t.Devices.GetPluginParameterCount(-1);
        yield return (n == Params, $"Nota Twin exposes {Params} params (got {n})");
        var ids = new HashSet<string>();
        bool named = true;
        for (int i = 0; i < n; i++)
        {
            ids.Add(t.Devices.GetPluginParameterId(-1, i));
            named &= !string.IsNullOrEmpty(t.Devices.GetPluginParameterName(-1, i));
        }
        yield return (ids.Count == n && !ids.Contains("") && named, "twin param ids are unique + non-empty, every param has a name");

        // Layout: globals, then per part its side-less block, side A, side B; Upper B's mod-env Exp (#531) ends it.
        bool layout = Pi(t, "mode") == 0 && Pi(t, "lo.morph") == 21 && Pi(t, "up.b.menvexp") == n - 1
                      && Pi(t, "lo.b.ldcut") - Pi(t, "lo.a.ldcut") == 173
                      && Pi(t, "up.a.ldcut") - Pi(t, "lo.a.ldcut") == 144 + 2 * 173;
        yield return (layout, "twin params follow the [globals][part][A][B] × 2 layout");

        // A project saved before the envelope shapes (#531): its side blocks were 9 floats
        // shorter. Build that blob from today's state and load it — every value lands on its
        // own param again and the shapes keep their defaults (Exp on, straight).
        using (var me = new Nota.Engine.Engine())
        {
            var mt = AddTwin(me);
            P(mt, "lo.b.ldcut", 0.83f); P(mt, "up.a.m3amt", 0.21f); P(mt, "up.b.o1wave", 0.66f);
            int laneParam = Pi(mt, "up.a.m3amt");
            TwinPatterns.Do(Edit(mt), TwinPatterns.Act.MotionTarget, 0 << 16 | laneParam);
            var full = mt.Devices.GetPluginState(-1);
            int count = BitConverter.ToInt32(full, 4);
            var keep = new List<int>();
            for (int i = 0; i < count; i++)
            {
                string leaf = mt.Devices.GetPluginParameterId(-1, i).Split('.')[^1];
                if (!ShapeLeaves.Contains(leaf)) keep.Add(i);
            }
            bool shapeIds = count - keep.Count == 2 * 2 * 9;
            var old = new List<byte>(full.AsSpan(0, 4).ToArray());
            old.AddRange(BitConverter.GetBytes(keep.Count));
            foreach (int i in keep) old.AddRange(full.AsSpan(8 + i * 4, 4).ToArray());
            old.AddRange(full.AsSpan(8 + count * 4).ToArray());   // the pattern block
            // Its motion lanes named the old index too. Pattern 0's lane 0 target follows the
            // block's byte count (4), its magic (4), the length (1) and 64 steps of 9 bytes.
            int laneAt = 8 + keep.Count * 4 + 4 + 4 + 1 + 64 * 9;
            var oldBytes = old.ToArray();
            bool laneThere = BitConverter.ToUInt16(oldBytes, laneAt) == laneParam;
            BitConverter.GetBytes((ushort)keep.IndexOf(laneParam)).CopyTo(oldBytes, laneAt);
            var nt = AddTwin(me);
            P(nt, "lo.a.fenvexp", 0f);
            nt.Devices.SetPluginState(-1, oldBytes);
            bool laneMoved = laneThere && keep.IndexOf(laneParam) != laneParam
                             && TwinPatterns.FromState(nt.Devices.GetPluginState(-1))?[0].Lanes[0].Target == laneParam;
            bool sameVals = keep.All(i => nt.Devices.GetPluginParameter(-1, i) == mt.Devices.GetPluginParameter(-1, i));
            bool shapes = G(nt, "lo.a.fenvexp") == 1f && G(nt, "up.b.menvrcurve") == 0.5f;
            yield return (shapeIds && sameVals && shapes && G(nt, "up.b.o1wave") == 0.66f && laneMoved,
                $"a Twin state from before the envelope shapes loads value for value, motion lanes on their own params (kept {keep.Count} of {count}, lane {laneThere}/{laneMoved})");
            // A MIDI mapping saved then (midimap.json, by index) finds the same control today.
            int moved = Enumerable.Range(0, keep.Count).Count(o => mt.Devices.GetPluginParameterIndexFromV1(-1, o) != keep[o]);
            yield return (moved == 0 && mt.Devices.GetPluginParameterIndexFromV1(-1, count) == count,
                $"a MIDI mapping's Twin index from before the envelope shapes points at its own control again ({moved} of {keep.Count} off)");
        }
        yield return (t.Devices.GetPluginParameterName(-1, Pi(t, "up.b.ldcut")) == "Upper B · Ladder Cutoff",
            $"twin names carry part and side (got '{t.Devices.GetPluginParameterName(-1, Pi(t, "up.b.ldcut"))}')");
        yield return (Math.Abs(G(t, "lo.a.ldcut") - G(t, "lo.b.ldcut")) < 1e-6 && Math.Abs(G(t, "lo.a.m7amt") - 0.5f) < 1e-6
                      && t.Devices.GetPluginParameterText(-1, Pi(t, "lo.m1.src")) == "Pressure" && t.Devices.GetPluginParameterText(-1, Pi(t, "lo.m1.dst")) == "Ladder Cutoff"
                      && t.Devices.GetPluginParameterText(-1, Pi(t, "lo.m5.dst")) == "Morph" && t.Devices.GetPluginParameterText(-1, Pi(t, "lo.m7.src")) == "None",
            "twin Init: both sides equal; slots 1–6 hold the default expression routes, 7 on are empty");

        // State round trip onto another track.
        P(t, "lo.b.ldcut", 0.25f); P(t, "up.a.o2wave", 0.9f); P(t, "lo.m3.src", 4f / 63f); P(t, "lo.morph", 0.4f);
        var st = t.Devices.GetPluginState(-1);
        var t2 = AddTwin(e);
        t2.Devices.SetPluginState(-1, st);
        bool same = true;
        for (int i = 0; i < n; i++) same &= t2.Devices.GetPluginParameter(-1, i) == t.Devices.GetPluginParameter(-1, i);
        yield return (st.Length > 12 + 4 * n && same, $"twin state ({st.Length} bytes: params and patterns) restores every param on another track");

        // An older, shorter blob: its params load, the rest keep their defaults (FR-052).
        var t3 = AddTwin(e);
        var shortBlob = new byte[8 + 4 * 30 + 4];
        Array.Copy(st, 0, shortBlob, 0, 4);
        BitConverter.GetBytes(30u).CopyTo(shortBlob, 4);
        Array.Copy(st, 8, shortBlob, 8, 4 * 30);
        t3.Devices.SetPluginState(-1, shortBlob);
        yield return (Math.Abs(G(t3, "lo.morph") - 0.4f) < 1e-6 && Math.Abs(G(t3, "lo.b.ldcut") - G(t3, "lo.a.ldcut")) < 1e-6,
            "a shorter twin blob loads its params and leaves the rest at defaults");

        // A blob that isn't Twin's is ignored.
        var foreign = (byte[])st.Clone();
        foreign[0] ^= 0xFF;
        var t4 = AddTwin(e);
        t4.Devices.SetPluginState(-1, foreign);
        yield return (Math.Abs(G(t4, "lo.morph")) < 1e-6, "a twin blob with a foreign magic is ignored");

        var dup = e.Tracks.Duplicate(t);
        yield return (dup is not null && Math.Abs(G(dup, "lo.b.ldcut") - 0.25f) < 1e-6 && Math.Abs(G(dup, "up.a.o2wave") - 0.9f) < 1e-6,
            "duplicate track clones the twin patch");

        var other = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
        yield return (other.Devices.TrySetBuiltinInstrument(18) && other.Devices.InstrumentKind == 18, "replace swaps an instrument for Nota Twin");

        var silent = Render(e, 4096);
        yield return (silent.All(float.IsFinite), "the twin shell renders finite");

        // ---- the voice (US1) ----------------------------------------------------------------
        int[] chord = { 48, 55, 60, 64 };
        var (tw, _) = Hold(chord, Sr * 2);
        var (vo, _) = Hold(chord, Sr * 2, volt: true);
        double d = Db(Rms(tw, Sr / 2)) - Db(Rms(vo, Sr / 2));
        yield return (tw.All(float.IsFinite) && Math.Abs(d) <= 1.5, $"twin Init chord sits within ±1.5 dB of Volt's Init ({d:+0.00;-0.00} dB)");

        var (a3, v1) = Hold(new[] { 57 }, Sr);
        yield return (v1 == 1 && At(a3, 220, 4800) > 10 * At(a3, 233.08, 4800), "twin plays A3 at 220 Hz on one voice");

        var notes13 = Enumerable.Range(0, 13).Select(k => 40 + 3 * k).ToArray();
        var (o13, v13) = Hold(notes13, Sr / 2);
        yield return (v13 == 12 && o13.All(float.IsFinite), $"13 held notes sound on 12 voices ({v13})");
        var (o4, v4) = Hold(notes13, Sr / 2, (_, t5) => P(t5, "voices", 0f));
        yield return (v4 == 4, $"the voice cap holds the pool to 4 ({v4})");
        var (_, vu) = Hold(new[] { 48 }, Sr / 2, (_, t5) => P(t5, "lo.voicemode", 1f));
        yield return (vu == 12, $"Unison stacks every voice on one key ({vu})");
        var (_, vm) = Hold(new[] { 48, 60, 67 }, Sr / 2, (_, t5) => P(t5, "lo.voicemode", 1f / 3f));
        yield return (vm == 1, $"Mono plays one voice for a held chord ({vm})");

        var (lp, _) = Hold(new[] { 48 }, Sr, (_, t5) => { P(t5, "lo.a.o1bal", 0f); P(t5, "lo.a.mmcut", 0.55f); P(t5, "lo.a.mmmode", 0f); });
        var (hp, _) = Hold(new[] { 48 }, Sr, (_, t5) => { P(t5, "lo.a.o1bal", 0f); P(t5, "lo.a.mmcut", 0.55f); P(t5, "lo.a.mmmode", 0.667f); });
        yield return (At(lp, 130.81, 4800) > 10 * At(lp, 4186, 4800) && At(hp, 4186, 4800) > 3 * At(lp, 4186, 4800) && At(hp, 130.81, 4800) < 0.1 * At(lp, 130.81, 4800),
            "the multimode filter is a low-pass at mode 0 and a high-pass at 2/3");

        var (ls, _) = Hold(new[] { 60 }, Sr, (_, t5) => { P(t5, "lo.a.o1level", 0f); P(t5, "lo.a.ldres", 1f); P(t5, "lo.a.ldcut", 0.5f); P(t5, "lo.a.ldenv", 0.5f); });
        var (ms, _) = Hold(new[] { 60 }, Sr, (_, t5) => { P(t5, "lo.a.o1level", 0f); P(t5, "lo.a.o1bal", 0f); P(t5, "lo.a.mmres", 1f); P(t5, "lo.a.mmcut", 0.5f); });
        yield return (Db(Rms(ls, Sr / 2)) > -60 && Db(Rms(ms, Sr / 2)) > -60,
            $"both filters self-oscillate at full resonance with no source (ladder {Db(Rms(ls, Sr / 2)):0} dB, multimode {Db(Rms(ms, Sr / 2)):0} dB)");

        var (ex, _) = Hold(new[] { 36, 60, 84, 96 }, Sr * 2, (_, t5) =>
        {
            foreach (var id in new[] { "lo.a.brute", "lo.a.mmres", "lo.a.ldres", "lo.a.drive", "lo.a.o2level", "lo.a.noiselevel", "lo.a.fm21", "lo.a.fmfilt", "lo.a.o1metal" }) P(t5, id, 1f);
            P(t5, "lo.a.sync", 1f); P(t5, "lo.a.route", 0f); P(t5, "lo.a.o1bal", 0.5f); P(t5, "lo.a.o1wave", 0f);
        });
        yield return (ex.All(float.IsFinite) && Peak(ex) < 2.0, $"maximum Brute, resonance, drive, FM, sync and Metal stay finite and bounded (peak {Db(Peak(ex)):0.0} dB)");

        var pa = Play(512, Sr * 3);
        var pb = Play(77, Sr * 3);
        double md = 0;
        for (int i = 0; i < pa.Length; i++) md = Math.Max(md, Math.Abs(pa[i] - pb[i]));
        yield return (Rms(pa) > 1e-3 && md == 0, $"a twin clip renders bit-identically at blocks of 512 and 77 (max diff {md:G3})");

        static double Diff(float[] x, float[] y) { double d = 0; for (int i = 0; i < x.Length; i++) d = Math.Max(d, Math.Abs(x[i] - y[i])); return d; }

        // ---- factory presets ------------------------------------------------------------------
        var cat = new FactoryPresetCatalog();
        var mine = cat.All().Where(p => p.IsInstrument && p.BuiltinKind == 18).ToList();
        var folders = mine.Select(p => p.Category).Distinct().ToList();
        yield return (mine.Count >= 110 && folders.Count >= 11, $"Nota Twin ships ≥ 110 factory presets in ≥ 11 folders ({mine.Count} in {string.Join(", ", folders)})");
        var bad = mine.SelectMany(p => cat.Document(p.Id)!.NamedParams!.Keys.Where(k => !ids.Contains(k)).Select(k => $"{p.DisplayName}:{k}")).ToList();
        yield return (bad.Count == 0, $"every Twin preset param id exists{(bad.Count > 0 ? " — bad: " + string.Join(", ", bad) : "")}");
        var tp = AddTwin(e);
        // Settle the heap first, so a collection left over from earlier tests doesn't land in the timing.
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        int fails = 0;
        double slowest = 0;
        var samples = new SampleProvenance(e.Tracks);
        foreach (var p in mine)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (cat.ApplyInPlace(tp, e.History, samples, p.Id, -1).Length != 0) fails++;
            slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
        }
        yield return (fails == 0 && slowest < 50, $"every Twin preset applies in place, the slowest in {slowest:0.0} ms (< 50; {fails} failed)");
        // SC-011: Split / Layer presets, and one plays its parts where it says.
        var two = mine.Where(p => cat.Document(p.Id)!.NamedParams!.TryGetValue("mode", out var mdv) && mdv > 0.25f).ToList();
        var bassPad = two.FirstOrDefault(p => p.DisplayName == "Bass + Pad Split");
        bool splits = false;
        if (bassPad.Id is not null)
        {
            using var se = new Nota.Engine.Engine();
            var bt = AddTwin(se);
            cat.ApplyInPlace(bt, se.History, new SampleProvenance(se.Tracks), bassPad.Id, -1);
            se.Midi.NoteOn(bt, 36, 0.8f); se.Midi.NoteOn(bt, 60, 0.8f); se.Midi.NoteOn(bt, 64, 0.8f);
            Render(se, 2048);
            var sc = new float[32];
            bt.ReadInstrumentScope(sc);
            splits = sc[4] == 1 && sc[5] == 2;
        }
        yield return (two.Count >= 6 && splits, $"≥ 6 factory presets split or layer the parts ({two.Count}); Bass + Pad Split plays C1 on Lower and C4 / E4 on Upper");

        // The preset name and its "modified" mark (specs/048), and a user preset of the sound.
        const PresetSurfaceKind Inst = PresetSurfaceKind.Instrument;
        var first = mine[0];
        string pw = PresetEdit.Apply(tp, e.Mixer, e.History, Inst, -1, first.Id, first.DisplayName,
            () => cat.ApplyInPlace(tp, e.History, samples, first.Id, -1));
        bool tagged = pw == "" && PresetEdit.Name(tp, Inst, -1) == first.DisplayName && tp.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 0;
        float cut0 = G(tp, "lo.b.ldcut");
        P(tp, "lo.b.ldcut", cut0 > 0.5f ? 0.2f : 0.8f);
        bool marked = tp.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 1;
        P(tp, "lo.b.ldcut", cut0);
        yield return (tagged && marked && tp.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 0,
            "a Twin preset names the card; moving a side-B knob marks it modified, moving it back clears the mark");
        P(tp, "lo.b.o2wave", 0.33f); P(tp, "lo.m9.src", 3 / 63f); P(tp, "lo.m9.dst", 1 / 255f); P(tp, "lo.a.m9amt", 0.8f);
        var doc = PresetService.Capture(tp, e.Audio, samples, -1, "Mine")!;
        var tq = AddTwin(e);
        PresetService.ApplyInPlace(doc, tq, e.History, samples, -1);
        int pcount = tp.Devices.GetPluginParameterCount(-1), diffs = 0;
        for (int i = 0; i < pcount; i++) if (tp.Devices.GetPluginParameterId(-1, i) != "view" && tp.Devices.GetPluginParameter(-1, i) != tq.Devices.GetPluginParameter(-1, i)) diffs++;
        yield return (doc.NamedParams!.Count >= pcount - 1 && diffs == 0, $"a user preset keeps both sides and the matrix ({doc.NamedParams.Count} params; {diffs} differ after applying it)");
        var off = new List<string>();
        int twoSided = 0;
        foreach (var p in mine)
        {
            float[]? sideA = null;
            foreach (float morph in new[] { 0f, 1f })
            {
                var b = Play(512, Sr * 2, (e2, t5) =>
                {
                    cat.ApplyInPlace(t5, e2.History, new SampleProvenance(e2.Tracks), p.Id, -1);
                    P(t5, "lo.morph", morph); P(t5, "up.morph", morph);
                    t5.Clips.AddMidi(0.0, 8.0);
                    t5.Clips.SetNotes(0, new[] { 48, 52, 55, 60, 64, 67, 71, 72 }.Select(n => new MidiNote(n, 0, 3, 100f / 127f)).ToArray());
                });
                double r = Rms(b), pk = Peak(b);
                if (!b.All(float.IsFinite) || r < 0.003 || pk >= 1.0) off.Add($"{p.DisplayName} {(morph == 0 ? "A" : "B")} ({Db(r):0} dB / peak {Db(pk):0.0} dB)");
                if (sideA is null) sideA = b;
                else if (Diff(sideA, b) > 0.01) twoSided++;
            }
        }
        yield return (off.Count == 0, $"every Twin preset sounds an 8-note chord at velocity 100 on both sides, finite, peak under 0 dBFS{(off.Count > 0 ? " — " + string.Join(", ", off) : "")}");
        yield return (twoSided == mine.Count, $"every Twin preset's side B differs from its side A ({twoSided}/{mine.Count})");

        // ---- the morph (US2) --------------------------------------------------------------------
        var atB = Chord((e2, t5) => { TwoSided(e2, t5); P(t5, "lo.morph", 1f); });
        var bOnly = Chord((e2, t5) => { TwoSided(e2, t5); CopySide(t5, 'b', 'a'); P(t5, "lo.morph", 0f); });
        var atA = Chord((e2, t5) => { TwoSided(e2, t5); P(t5, "lo.morph", 0f); });
        var aHalf = Chord((e2, t5) => { TwoSided(e2, t5); CopySide(t5, 'a', 'b'); P(t5, "lo.morph", 0.5f); });
        yield return (Rms(atB) > 1e-3 && Diff(atB, bOnly) == 0, $"Morph 1 renders exactly side B alone (max diff {Diff(atB, bOnly):G3})");
        yield return (Rms(atA) > 1e-3 && Diff(atA, aHalf) == 0, $"with both sides equal the morph changes nothing (max diff {Diff(atA, aHalf):G3})");
        yield return (Diff(atA, atB) > 0.01, "sides A and B sound different");
        int beat = Sr / 2;
        var sweep = Chord(TwoSided, perBlock: (_, t5, blk) => P(t5, "lo.morph", Math.Clamp((blk * 128 - Sr / 2) / (float)beat, 0f, 1f)));
        double own = Math.Max(MaxStep(atA, Sr / 2, Sr), MaxStep(atB, Sr / 2, Sr)), sw = MaxStep(sweep, Sr / 2, Sr);
        yield return (sweep.All(float.IsFinite) && sw <= own * 1.25, $"a one-beat Morph sweep adds no jump of its own (largest step {sw:0.000} vs the sides' {own:0.000})");

        // Side edits: A → B, then undo, then swap — each one undo step.
        using (var se = new Nota.Engine.Engine())
        {
            var tt = AddTwin(se);
            TwoSided(se, tt);
            se.History.Clear();
            float b0 = G(tt, "lo.b.ldcut"), a0 = G(tt, "lo.a.ldcut");
            int wrote = Nota.Application.Twin.TwinSides.Apply(Edit(tt), Nota.Application.Twin.TwinSides.Edit.CopyAToB);
            bool copied = wrote == 173 && G(tt, "lo.b.ldcut") == a0 && G(tt, "lo.b.sync") == G(tt, "lo.a.sync");
            bool canUndo = se.History.CanUndo, u = se.History.Undo();
            bool undone = u && G(tt, "lo.b.ldcut") == b0 && G(tt, "lo.b.o1wave") == 1f && !se.History.CanUndo;
            yield return (copied && canUndo && undone, $"A → B copies all 173 side params in one undo step (wrote {wrote})");
            Nota.Application.Twin.TwinSides.Apply(Edit(tt), Nota.Application.Twin.TwinSides.Edit.Swap);
            bool swapped = G(tt, "lo.a.ldcut") == b0 && G(tt, "lo.b.ldcut") == a0;
            yield return (swapped && se.History.Undo() && G(tt, "lo.a.ldcut") == a0 && !se.History.CanUndo, "Swap exchanges the sides in one undo step");
        }

        // ---- expression (US3) ---------------------------------------------------------------------
        yield return (t.Devices.InstrumentSupportsMpe, "Nota Twin reports MPE support");
        int[] six = { 48, 52, 55, 58, 62, 65 };   // no note an octave of another
        double[] fund = six.Select(nv => 440 * Math.Pow(2, (nv - 69) / 12.0)).ToArray();
        float[] Expr(Action<Nota.Engine.Engine, Track>? after)
        {
            using var xe = new Nota.Engine.Engine();
            var xt = AddTwin(xe);
            P(xt, "lo.a.ldcut", 0.4f); P(xt, "lo.a.drift", 0f);
            Render(xe, 512);
            foreach (var nv in six) xe.Midi.NoteOn(xt, nv, 0.8f);
            after?.Invoke(xe, xt);
            return Render(xe, Sr);
        }
        var plain = Expr(null);
        var pressed = Expr((xe, xt) => xe.Midi.SendExpression(xt, 55, ExpressionDimension.Pressure, 1f));
        double worst = 0;
        for (int k = 0; k < six.Length; k++)
            if (six[k] != 55) worst = Math.Max(worst, Math.Abs(Db(At(pressed, fund[k], 4800)) - Db(At(plain, fund[k], 4800))));
        double self = Math.Abs(Db(At(pressed, 196 * 3, 4800)) - Db(At(plain, 196 * 3, 4800)));
        yield return (worst <= 0.5 && self > 1, $"pressure on one note of a 6-note chord opens only that note (others within {worst:0.00} dB, its 3rd harmonic {self:+0.0;-0.0} dB)");

        var bent = Expr((xe, xt) => xe.Midi.SendExpression(xt, 55, ExpressionDimension.Bend, 2f));
        double bworst = 0;
        for (int k = 0; k < six.Length; k++)
            if (six[k] != 55) bworst = Math.Max(bworst, Math.Abs(Db(At(bent, fund[k], 4800)) - Db(At(plain, fund[k], 4800))));
        yield return (bworst <= 0.5 && At(bent, 220, 4800) > 4 * At(plain, 220, 4800) && At(bent, 196, 4800) < 0.5 * At(plain, 196, 4800),
            $"a per-note bend of +2 st moves G3 to A3 and leaves the others (within {bworst:0.00} dB)");

        var chan = Expr((xe, xt) => xe.Midi.SendExpression(xt, -1, ExpressionDimension.Pressure, 1f));
        int brighter = 0;
        for (int k = 0; k < six.Length; k++) if (Db(At(chan, fund[k] * 3, 4800)) - Db(At(plain, fund[k] * 3, 4800)) > 1) brighter++;
        yield return (brighter == six.Length, $"channel pressure opens every voice ({brighter}/{six.Length} brighter)");

        var padX = Expr((_, xt) => { P(xt, "lo.a.o1bal", 0f); P(xt, "lo.a.mmcut", 0.5f); P(xt, "padx", 1f); });
        var padX0 = Expr((_, xt) => { P(xt, "lo.a.o1bal", 0f); P(xt, "lo.a.mmcut", 0.5f); });
        var padY = Expr((_, xt) => { P(xt, "lo.b.ldcut", 0.9f); P(xt, "pady", 1f); });
        var padY0 = Expr((_, xt) => P(xt, "lo.b.ldcut", 0.9f));
        yield return (Diff(padX, padX0) > 0.01 && Diff(padY, padY0) > 0.01, "the pad's X moves the multimode cutoff and its Y the morph");

        // ---- the matrix (US4) ---------------------------------------------------------------------
        using (var me = new Nota.Engine.Engine())
        {
            var mt = AddTwin(me);
            var srcBad = new List<string>();
            for (int k = 0; k < TwinMatrix.Sources.Length; k++)
            {
                P(mt, "lo.m64.src", k / 63f);
                if (mt.Devices.GetPluginParameterText(-1, Pi(mt, "lo.m64.src")) != TwinMatrix.Sources[k]) srcBad.Add(TwinMatrix.Sources[k]);
            }
            var dstBad = new List<string>();
            for (int k = 0; k < TwinMatrix.DestinationCount; k++)
            {
                P(mt, "lo.m64.dst", k / 255f);
                string dn = mt.Devices.GetPluginParameterText(-1, Pi(mt, "lo.m64.dst"));
                if (dn != TwinMatrix.DestinationName(Edit(mt), k)) dstBad.Add($"{k}:{dn}");
            }
            P(mt, "lo.m64.dst", TwinMatrix.DestinationCount / 255f);
            yield return (srcBad.Count == 0 && dstBad.Count == 0 && mt.Devices.GetPluginParameterText(-1, Pi(mt, "lo.m64.dst")) == "",
                $"the app's matrix tables match the engine's ({TwinMatrix.Sources.Length} sources, {TwinMatrix.DestinationCount} destinations){(srcBad.Count + dstBad.Count > 0 ? " — " + string.Join(", ", srcBad.Concat(dstBad)) : "")}");

            P(mt, "lo.m64.src", 0f); P(mt, "lo.m64.dst", 0f);
            me.History.Clear();
            var before = TwinMatrix.Routes(Edit(mt)).Count;
            int slot = TwinMatrix.Add(Edit(mt), 2, TwinMatrix.DestinationOfSide("o1wave"), 0.5f, -0.5f);
            bool added = slot == 7 && TwinMatrix.Routes(Edit(mt)).Count == before + 1;
            bool undone = me.History.Undo() && TwinMatrix.Routes(Edit(mt)).Count == before && !me.History.CanUndo;
            int filled = 0;
            while (TwinMatrix.Add(Edit(mt), 1, TwinMatrix.DestinationOfSide("ldcut"), 0.1f, 0.1f) > 0) filled++;
            yield return (added && undone && filled == 64 - before && TwinMatrix.Add(Edit(mt), 1, 1, 0.1f, 0.1f) == -1,
                $"a route lands in the first free slot and undoes in one step; the matrix fills at 64 and then refuses ({before} defaults + {filled})");
            TwinMatrix.Remove(Edit(mt), 30);
            yield return (TwinMatrix.Routes(Edit(mt)).Count == 63 && TwinMatrix.Add(Edit(mt), 1, 1, 0.1f, 0.1f) == 30, "removing a route frees its slot");
        }

        // A route of depth 0 changes nothing; a depth on B only follows the morph.
        void Lfo2Cut(Track xt, float a, float b)
        {
            P(xt, "lo.m7.src", 2 / 63f); P(xt, "lo.m7.dst", TwinMatrix.DestinationOfSide("ldcut") / 255f);
            P(xt, "lo.a.m7amt", 0.5f + 0.5f * a); P(xt, "lo.b.m7amt", 0.5f + 0.5f * b);
            P(xt, "lo.a.lfo2rate", 0.8f); P(xt, "lo.b.lfo2rate", 0.8f);
        }
        var none = Chord((_, xt) => P(xt, "lo.a.ldcut", 0.5f));
        var zero = Chord((_, xt) => { P(xt, "lo.a.ldcut", 0.5f); Lfo2Cut(xt, 0f, 0f); });
        yield return (Diff(none, zero) == 0, $"a route of depth 0 renders exactly like no route (max diff {Diff(none, zero):G3})");
        var onlyB0 = Chord((_, xt) => { P(xt, "lo.a.ldcut", 0.5f); P(xt, "lo.b.ldcut", 0.5f); Lfo2Cut(xt, 0f, 0.6f); });
        var onlyB1 = Chord((_, xt) => { P(xt, "lo.a.ldcut", 0.5f); P(xt, "lo.b.ldcut", 0.5f); Lfo2Cut(xt, 0f, 0.6f); P(xt, "lo.morph", 1f); });
        yield return (Diff(onlyB0, none) == 0 && Diff(onlyB1, none) > 0.01, "a route deep on side B only moves the sound as the morph reaches B");

        // Pressure → Morph (the default cutoff routes cleared): only the pressed note morphs.
        float[] PressMorph(bool press) => Expr((xe, xt) =>
        {
            for (int r = 1; r <= 6; r++) P(xt, $"lo.m{r}.dst", 0f);
            TwinMatrix.Add(Edit(xt), 10, 1, 1f, 1f);
            P(xt, "lo.b.ldcut", 0.95f); P(xt, "lo.b.ldres", 0.4f);
            if (press) xe.Midi.SendExpression(xt, 55, ExpressionDimension.Pressure, 1f);
        });
        var pm0 = PressMorph(false);
        var pm1 = PressMorph(true);
        double mworst = 0;
        for (int k = 0; k < six.Length; k++)
            if (six[k] != 55) mworst = Math.Max(mworst, Math.Abs(Db(At(pm1, fund[k], 4800)) - Db(At(pm0, fund[k], 4800))));
        double mself = Math.Abs(Db(At(pm1, 196 * 3, 4800)) - Db(At(pm0, 196 * 3, 4800)));
        yield return (mworst <= 0.5 && mself > 1, $"pressure routed to the Morph morphs only the pressed note (others within {mworst:0.00} dB, its 3rd harmonic {mself:+0.0;-0.0} dB)");

        // MCP: read the patch and set a route by name.
        using (var ce = new Nota.Engine.Engine())
        {
            var ct = AddTwin(ce);
            var mcp = new Nota.Mcp.Tools.TwinTools(ce.Tracks, ce.History, new SyncDispatch(), new NoRefresh());
            P(ct, "lo.b.ldcut", 0.9f);
            string r1 = mcp.SetTwinRoute(ct.Id, "lfo 3", "Osc1 Wave", 40, -20).Result;
            string r2 = mcp.SetTwinRoute(ct.Id, "Nope", "Morph").Result;
            var rd = mcp.ReadTwin(ct.Id).Result!;
            bool routeOk = r1.StartsWith("slot 7: LFO 3 → Osc1 Wave") && r2.StartsWith("error") && rd.Routes.Length == 7
                           && rd.Routes[^1] is { Source: "LFO 3", Destination: "Osc1 Wave", DepthAPercent: 40, DepthBPercent: -20 };
            bool readOk = rd.Sound.Any(x => x.Id == "ldcut" && x.Differs) && rd.Summary.Contains("1 of") && ce.History.Undo() && TwinMatrix.Routes(Edit(ct)).Count == 6;
            yield return (routeOk && readOk, $"MCP set_twin_route adds a named route in one undo step and read_twin reports sides and routes ({r1} | {r2})");
            yield return (mcp.ReadTwin(ce.Tracks.AddInstrument(InstrumentKind.VoltSynth).Id).Result is null, "read_twin answers null for another instrument");
            P(ct, "mode", 1f); P(ct, "splitkey", 48f / 127f); P(ct, "share", 0.25f);
            string cpart = mcp.CopyTwinPart(ct.Id, "lower_to_upper").Result;
            var up = mcp.ReadTwin(ct.Id, "up").Result!;
            bool partsOk = cpart.StartsWith("lower_to_upper:") && up.Parts is { Layout: "Split", SplitKey: "C3", LowerVoices: 4, UpperVoices: 8 }
                && up.Routes.Length == 6 && up.Summary.Contains("Split at C3 4 + 8") && up.Summary.Contains("Upper");
            yield return (partsOk && ce.History.Undo() && G(ct, "up.b.ldcut") != 0.9f, $"MCP copy_twin_part copies a part in one undo step; read_twin reports the layout ({up.Summary})");
            P(ct, "mode", 0f);
            string sm = mcp.SetTwinMorphSide(ct.Id, "b", "o1wave=1; ldres=0.6, nope=1").Result;
            bool sideSet = sm.StartsWith("error: unknown or malformed: nope") && G(ct, "lo.b.o1wave") == 1f && Math.Abs(G(ct, "lo.b.ldres") - 0.6f) < 1e-6 && G(ct, "lo.a.o1wave") != 1f;
            string cp = mcp.CopyTwinSide(ct.Id, "b_to_a").Result;
            bool copiedA = cp.StartsWith("b_to_a: 173") && G(ct, "lo.a.o1wave") == 1f && ce.History.Undo() && G(ct, "lo.a.o1wave") != 1f;
            yield return (sideSet && copiedA, $"MCP set_twin_morph_side writes one side, copy_twin_side copies it in one undo step ({sm} | {cp})");
        }

        // ---- effects (US5) ------------------------------------------------------------------------
        float[] Fx(Action<Nota.Engine.Engine, Track> setup, int bpm = 120, double secs = 2.0, double noteBeats = 3.5)
        {
            using var fe = new Nota.Engine.Engine();
            fe.Transport.SetBpm(bpm);
            var ft = AddTwin(fe);
            setup(fe, ft);
            ft.Clips.AddMidi(0.0, 16.0);
            ft.Clips.SetNotes(0, new[] { 48, 55, 60, 64 }.Select(nv => new MidiNote(nv, 0, noteBeats, 0.8f)).ToArray());
            var o = new float[(int)(secs * Sr) * 2];
            var tmp = new float[256 * 2];
            fe.Transport.Seek(0); fe.Transport.Play();
            for (int done = 0; done < o.Length / 2;) { int m = Math.Min(256, o.Length / 2 - done); fe.RenderOffline(tmp, m, Sr); Array.Copy(tmp, 0, o, done * 2, m * 2); done += m; }
            return o;
        }
        void AllFx(Nota.Engine.Engine _, Track ft) { P(ft, "lo.a.modfxon", 1f); P(ft, "lo.a.dlyon", 1f); P(ft, "lo.a.revon", 1f); }
        var dry = Fx((_, _) => { });
        var bypassed = Fx((fe, ft) => { AllFx(fe, ft); P(ft, "lo.fxon", 0f); });
        yield return (Diff(dry, bypassed) == 0, $"the effects section off renders exactly the voices alone (max diff {Diff(dry, bypassed):G3})");
        var heard = new List<string>();
        foreach (var (name, setup) in new (string, Action<Nota.Engine.Engine, Track>)[]
                 {
                     ("chorus", (_, ft) => { P(ft, "lo.a.modfxon", 1f); P(ft, "lo.a.modfxtype", 0f); }),
                     ("flanger", (_, ft) => { P(ft, "lo.a.modfxon", 1f); P(ft, "lo.a.modfxtype", 1f / 3f); }),
                     ("phaser", (_, ft) => { P(ft, "lo.a.modfxon", 1f); P(ft, "lo.a.modfxtype", 2f / 3f); }),
                     ("ensemble", (_, ft) => { P(ft, "lo.a.modfxon", 1f); P(ft, "lo.a.modfxtype", 1f); }),
                     ("delay", (_, ft) => P(ft, "lo.a.dlyon", 1f)),
                     ("reverb", (_, ft) => P(ft, "lo.a.revon", 1f)),
                 })
        {
            var w = Fx(setup);
            if (w.All(float.IsFinite) && Diff(w, dry) > 0.005 && Peak(w) < 1.0) heard.Add(name);
        }
        yield return (heard.Count == 6, $"every effect is heard, finite, under 0 dBFS ({string.Join(", ", heard)})");

        // A synced 1/4 delay of a short note: the echo lands a beat later at either tempo.
        double EchoAt(int bpm)
        {
            var o = Fx((_, ft) => { P(ft, "lo.a.dlyon", 1f); P(ft, "lo.a.dlysync", 1f); P(ft, "lo.a.dlydiv", 5f / 7f);
                P(ft, "lo.a.dlyfb", 0f); P(ft, "lo.a.dlymix", 0.5f); P(ft, "lo.a.dlypingpong", 0f); P(ft, "lo.a.aenvr", 0.05f); }, bpm, 1.5, 0.1);
            // From the direct sound's loudest window to the echo's: the note's own rise cancels out.
            int win = Sr / 200, split = (int)(0.25 * 60.0 / bpm * Sr);
            int Loudest(int from, int to)
            {
                int best = from; double bestE = -1;
                for (int at = from; at + win < to; at += win)
                {
                    double en = 0;
                    for (int i = at; i < at + win; i++) en += o[2 * i] * (double)o[2 * i];
                    if (en > bestE) { bestE = en; best = at; }
                }
                return best;
            }
            return (Loudest(split, o.Length / 2) - Loudest(0, split)) / (double)Sr;
        }
        double e120 = EchoAt(120), e90 = EchoAt(90);
        yield return (Math.Abs(e120 - 0.5) < 0.03 && Math.Abs(e90 - 2.0 / 3.0) < 0.03, $"a synced 1/4 delay follows the tempo (echo {e120:0.000} s after the note at 120 BPM, {e90:0.000} s at 90)");

        // A long reverb keeps ringing after the note: the instrument doesn't sleep through its tail.
        var tail = Fx((_, ft) => { P(ft, "lo.a.revon", 1f); P(ft, "lo.a.revsize", 1f); P(ft, "lo.a.revmix", 0.6f); P(ft, "lo.a.aenvr", 0.05f); }, 120, 6.0, 0.5);
        var noRev = Fx((_, ft) => P(ft, "lo.a.aenvr", 0.05f), 120, 6.0, 0.5);
        double Win(float[] o, double t0, double t1) { double en = 0; int a = (int)(t0 * Sr), b = (int)(t1 * Sr); for (int i = a; i < b; i++) en += o[2 * i] * (double)o[2 * i]; return Math.Sqrt(en / (b - a)); }
        yield return (Win(tail, 1.0, 1.5) > 1e-3 && Win(noRev, 1.0, 1.5) < 1e-5, $"a reverb tail rings past the note ({Db(Win(tail, 1.0, 1.5)):0} dB 0.75 s after it, {Db(Win(noRev, 1.0, 1.5)):0} dB without)");

        // ---- the sequencer (US8) --------------------------------------------------------------------
        foreach (var r in SequencerChecks()) yield return r;
        foreach (var r in PatternLaneChecks()) yield return r;

        // ---- Split / Layer (US9) ------------------------------------------------------------------
        foreach (var r in PartChecks()) yield return r;
        foreach (var r in EdgeChecks()) yield return r;
        foreach (var r in ReviewChecks()) yield return r;
    }

    // Lower panned hard left, Upper hard right, so a channel says which part played.
    private static (Nota.Engine.Engine E, Track T) PartRig(int mode, float splitKey = 48f / 127f, float share = 0.5f)
    {
        var e = new Nota.Engine.Engine();
        var t = AddTwin(e);
        P(t, "mode", mode / 2f); P(t, "splitkey", splitKey); P(t, "share", share);
        P(t, "lo.pan", 0f); P(t, "up.pan", 1f);
        P(t, "lo.a.spread", 0f); P(t, "up.a.spread", 0f);
        Render(e, 512);
        return (e, t);
    }
    private static double Ch(float[] st, int ch) { double s = 0; for (int i = ch; i < st.Length; i += 2) s += st[i] * (double)st[i]; return Math.Sqrt(s / (st.Length / 2)); }

    private static IEnumerable<(bool, string)> PartChecks()
    {
        {
            var (e, t) = PartRig(2);
            using (e)
            {
                e.Midi.NoteOn(t, 47, 0.8f);
                var lowKey = Render(e, Sr / 2);
                e.Midi.NoteOff(t, 47); Render(e, Sr);
                e.Midi.NoteOn(t, 48, 0.8f);
                var highKey = Render(e, Sr / 2);
                yield return (Ch(lowKey, 0) > 100 * Ch(lowKey, 1) && Ch(highKey, 1) > 100 * Ch(highKey, 0),
                    $"Split at C3: B2 plays the Lower part, C3 the Upper (B2 L {Db(Ch(lowKey, 0)):0} / R {Db(Ch(lowKey, 1)):0} dB; C3 L {Db(Ch(highKey, 0)):0} / R {Db(Ch(highKey, 1)):0} dB)");
            }
        }
        {
            var (e, t) = PartRig(2, 60f / 127f, 0.25f); // Lower 4, Upper 8
            using (e)
            {
                foreach (var nv in new[] { 36, 38, 40, 41, 43, 45 }) e.Midi.NoteOn(t, nv, 0.8f);
                foreach (var nv in new[] { 60, 62, 64, 65, 67, 69, 71, 72, 74 }) e.Midi.NoteOn(t, nv, 0.8f);
                Render(e, 4096);
                var sc = new float[32];
                t.ReadInstrumentScope(sc);
                yield return (sc[4] == 4 && sc[5] == 8, $"a 4 + 8 share: six low keys sound on 4 voices, nine high ones on Upper's 8 ({sc[4]} + {sc[5]})");
            }
        }
        {
            var (e, t) = PartRig(1);
            using (e)
            {
                e.Midi.NoteOn(t, 60, 0.8f);
                var both = Render(e, Sr / 2);
                yield return (t.ActiveVoiceCount == 2 && Ch(both, 0) > 1e-3 && Ch(both, 1) > 1e-3, "Layer: one key plays both parts, each through its own pan");
                foreach (var nv in new[] { 48, 52, 55 }) e.Midi.NoteOn(t, nv, 0.8f);
                Render(e, 2048);
                P(t, "mode", 0f); // back to Single with keys down
                Render(e, 2048);
                foreach (var nv in new[] { 48, 52, 55, 60 }) e.Midi.NoteOff(t, nv);
                var rest = Render(e, Sr * 2);
                yield return (t.ActiveVoiceCount == 0 && Rms(rest, Sr) < 1e-5, $"changing the layout with keys down leaves no note hanging ({t.ActiveVoiceCount} voices)");
            }
        }
        {
            // The sequencer on Upper only, in a Layer.
            var (e, t) = SeqRig(120, Enumerable.Repeat("C3:100:50%", 8).ToArray(), (_, y) =>
            {
                P(y, "mode", 0.5f); P(y, "seq.target", 0.5f); P(y, "lo.a.spread", 0f); P(y, "up.a.spread", 0f); P(y, "lo.pan", 0f); P(y, "up.pan", 1f);
                P(y, "up.a.o1level", 0f); P(y, "up.a.noiselevel", 1f); P(y, "up.a.aenva", 0f);
            });
            using (e)
            {
                var o = Roll(e, 1.0);
                yield return (Ch(o, 1) > 1e-3 && Ch(o, 0) < 1e-6, $"seq.target Upper: the pattern plays only the Upper part (L {Db(Ch(o, 0)):0} / R {Db(Ch(o, 1)):0} dB)");
            }
        }
        // Part edits (FR-075): copy Lower → Upper, then load a preset into Upper of a Single patch.
        using (var pe = new Nota.Engine.Engine())
        {
            var pt = AddTwin(pe);
            P(pt, "lo.a.ldcut", 0.2f); P(pt, "lo.b.o1wave", 1f); P(pt, "lo.voicemode", 1f);
            pe.History.Clear();
            int wrote = Nota.Application.Twin.TwinParts.Apply(Edit(pt), Nota.Application.Twin.TwinParts.Edit.CopyLowerToUpper);
            bool copied = G(pt, "up.a.ldcut") == 0.2f && G(pt, "up.b.o1wave") == 1f && G(pt, "up.voicemode") == 1f;
            bool undone = pe.History.Undo() && G(pt, "up.a.ldcut") != 0.2f && !pe.History.CanUndo;
            yield return (copied && undone, $"Copy Lower → Upper moves the whole part in one undo step (wrote {wrote})");

            var preset = new Dictionary<string, float> { ["lo.a.ldcut"] = 0.8f, ["lo.morph"] = 0.3f, ["lo.m1.src"] = 0f };
            string warn = Nota.Application.Twin.TwinParts.LoadIntoPart(Edit(pt), preset, "up");
            bool loaded = warn == "" && G(pt, "up.a.ldcut") == 0.8f && G(pt, "up.morph") == 0.3f && G(pt, "lo.a.ldcut") == 0.2f
                && G(pt, "mode") == 0.5f && G(pt, "up.b.o1wave") == pt.Devices.GetPluginParameterDefault(-1, Pi(pt, "up.b.o1wave"));
            bool back = pe.History.Undo() && G(pt, "mode") == 0f && G(pt, "up.a.ldcut") != 0.8f && !pe.History.CanUndo;
            yield return (loaded && back, "Load into Upper of a Single patch: Upper takes the preset, the current sound stays Lower, Layer — one undo step");

            // A saved user preset loads into a part the same way (FR-075).
            string pdir = Path.Combine(Path.GetTempPath(), "nota-twin-presets-" + Guid.NewGuid().ToString("N"));
            try
            {
                var src = AddTwin(pe);
                P(src, "lo.a.ldcut", 0.37f); P(src, "lo.b.o2wave", 1f);
                var store = new PresetStore(pe.Tracks, pe.History, new SampleProvenance(pe.Tracks), pe.Audio);
                bool saved = store.Save(src, PresetSurfaceKind.Instrument, -1, "My Twin", pdir);
                var file = new PresetLibrary().List(pdir).FirstOrDefault(x => x.DisplayName == "My Twin");
                var prm = file.Path is null ? null : store.InstrumentParams(file.Path);
                bool ok = saved && prm is not null && store.Describe(file.Path!) is { BuiltinKind: 18 }
                    && TwinParts.LoadIntoPart(Edit(pt), prm, "up") == "" && G(pt, "up.a.ldcut") == 0.37f && G(pt, "up.b.o2wave") == 1f;
                yield return (ok, "a saved Twin preset loads into the Upper part (the card's Parts › Load into Upper lists it)");
            }
            finally { try { Directory.Delete(pdir, true); } catch (IOException) { } }
        }
    }

    // A Twin with a clicky test voice (noise through an open ladder, instant attack, quick release,
    // no drift, no effects), the sequencer on at 1/16 playing `rows`, the transport rolling.
    private static (Nota.Engine.Engine E, Track T) SeqRig(int bpm, string[] rows, Action<Nota.Engine.Engine, Track>? setup = null)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(bpm);
        var t = AddTwin(e);
        foreach (var (id, v) in new[] { ("lo.a.o1level", 0f), ("lo.a.noiselevel", 1f), ("lo.a.ldcut", 1f), ("lo.a.aenva", 0f), ("lo.a.aenvr", 0f),
                     ("lo.a.drift", 0f), ("seq.on", 1f), ("seq.rate", 0.6f) })
            P(t, id, v);
        TwinPatterns.WritePattern(Edit(t), 0, rows);
        setup?.Invoke(e, t);
        return (e, t);
    }
    private static float[] Roll(Nota.Engine.Engine e, double secs, int block = 512, Action<int>? atBlock = null)
    {
        var o = new float[(int)(secs * Sr) * 2];
        var tmp = new float[block * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int done = 0, b = 0; done < o.Length / 2; b++) { atBlock?.Invoke(b); int m = Math.Min(block, o.Length / 2 - done); e.RenderOffline(tmp, m, Sr); Array.Copy(tmp, 0, o, done * 2, m * 2); done += m; }
        return o;
    }
    // Sample indices where the sound starts after at least `gap` samples of silence.
    private static List<int> Onsets(float[] st, int gap = 64)
    {
        var l = new List<int>();
        int quiet = gap;
        for (int i = 0; i < st.Length / 2; i++)
        {
            bool loud = Math.Abs(st[2 * i]) > 1e-7f || Math.Abs(st[2 * i + 1]) > 1e-7f;
            if (loud && quiet >= gap) l.Add(i);
            quiet = loud ? 0 : quiet + 1;
        }
        return l;
    }

    // ---- determinism and edge cases (T082, T083) ----------------------------------------------
    // A patch that uses everything that could drift: two layered parts, drift, the Random source,
    // effects, a sequencer pattern with a motion lane, and a clip.
    private static void Rich(Nota.Engine.Engine e, Track t)
    {
        P(t, "mode", 0.5f);
        foreach (var part in new[] { "lo", "up" })
        {
            P(t, $"{part}.a.drift", 0.8f); P(t, $"{part}.a.o2level", 0.7f); P(t, $"{part}.b.ldcut", 0.85f); P(t, $"{part}.morph", 0.4f);
            P(t, $"{part}.a.dlyon", 1f); P(t, $"{part}.a.revon", 1f); P(t, $"{part}.a.modfxon", 1f);
            TwinMatrix.Add(Edit(t), Array.IndexOf(TwinMatrix.Sources, "Random"), TwinMatrix.DestinationOfSide("mmcut"), 0.4f, 0.4f, part);
        }
        P(t, "up.octave", 0.75f);
        P(t, "seq.on", 1f); P(t, "seq.target", 0f);
        TwinPatterns.WritePattern(Edit(t), 0, new[] { "C3 G3:110:50%", ".", "A2:80:tie", "A2:70:30%", "D#3:90:60%", ".", "G3:100:40%", "F3:90:50%" });
        TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionTarget, Pi(t, "lo.morph"));
        for (int k = 0; k < 8; k++) TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionSet, k, k / 7f);
        t.Clips.AddMidi(0.0, 8.0);
        t.Clips.SetNotes(0, new[] { new MidiNote(72, 0.5, 1.5, 0.8f), new MidiNote(76, 2.0, 1.0, 0.6f) });
        e.History.Clear();
    }

    private static float[] Take(Nota.Engine.Engine e, int frames, double sr = Sr, int block = 512)
    {
        var o = new float[frames * 2];
        var tmp = new float[block * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int done = 0; done < frames;) { int m = Math.Min(block, frames - done); e.RenderOffline(tmp, m, sr); Array.Copy(tmp, 0, o, done * 2, m * 2); done += m; }
        e.Transport.Stop();
        return o;
    }

    // Transport stopped until the voices and the effects' tails are gone: the next start is a
    // silent one, which re-seeds the instrument (so it renders as a fresh one would).
    private static void Settle(Nota.Engine.Engine e, double sr = Sr)
    {
        var tmp = new float[4096 * 2];
        for (int k = 0; k < 6 * (int)sr / 4096; k++) e.RenderOffline(tmp, 4096, sr);
    }

    private static IEnumerable<(bool, string)> EdgeChecks()
    {
        // SC-006: an idle Twin (no notes, tails gone; a stopped sequencer included) costs what an
        // empty track does. Render time, best of five, transport stopped.
        double Cost(Action<Nota.Engine.Engine>? setup)
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            setup?.Invoke(e);
            var tmp = new float[512 * 2];
            for (int k = 0; k < 8 * Sr / 512; k++) e.RenderOffline(tmp, 512, Sr); // let every tail die
            double best = double.MaxValue;
            for (int run = 0; run < 5; run++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int k = 0; k < 5 * Sr / 512; k++) e.RenderOffline(tmp, 512, Sr);
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
            }
            return best;
        }
        double empty = Cost(e => e.Tracks.AddAudio());
        double idleTwin = Cost(e => { var t = AddTwin(e); Rich(e, t); e.Midi.NoteOn(t, 60, 0.8f); e.RenderOffline(new float[1024], 512, Sr); e.Midi.NoteOff(t, 60); });
        double busy = Cost(e => { var t = AddTwin(e); foreach (var nv in new[] { 48, 52, 55, 59 }) e.Midi.NoteOn(t, nv, 0.8f); });
        yield return (idleTwin <= empty * 1.5 + 2.0 && busy > idleTwin * 5,
            $"SC-006: an idle Twin with a stopped sequencer costs what an empty track does ({idleTwin:0.0} vs {empty:0.0} ms per 5 s; a held chord {busy:0} ms)");

        // FR-030: the release velocity of a note-off reaches the matrix ("Release velocity").
        double Tail(float? relVel)
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            P(t, "lo.a.aenvr", 0.25f);
            TwinMatrix.Add(Edit(t), Array.IndexOf(TwinMatrix.Sources, "Release velocity"), TwinMatrix.DestinationOfSide("aenvr"), 1f, 1f);
            Render(e, 512);
            e.Midi.NoteOn(t, 60, 0.8f);
            Render(e, Sr / 4);
            if (relVel is float rv) e.Midi.NoteOff(t, 60, rv); else e.Midi.NoteOff(t, 60);
            Render(e, Sr / 10);
            return Rms(Render(e, Sr / 2));
        }
        // …and through an Instrument Rack to a Twin on a chain.
        double RackTail(float relVel)
        {
            using var e = new Nota.Engine.Engine();
            var r = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var ir = r.Rack;
            ir.AddChain(18);
            void C(string id, float v)
            {
                for (int i = 0; i < ir.GetChainInstrumentParameterCount(0); i++)
                    if (ir.GetChainInstrumentParameterId(0, i) == id) { ir.SetChainInstrumentParameter(0, i, v); return; }
            }
            C("lo.a.aenvr", 0.25f); C("lo.b.aenvr", 0.25f);
            C("lo.m7.src", Array.IndexOf(TwinMatrix.Sources, "Release velocity") / 63f);
            C("lo.m7.dst", TwinMatrix.DestinationOfSide("aenvr") / 255f);
            C("lo.a.m7amt", 1f); C("lo.b.m7amt", 1f);
            Render(e, 512);
            e.Midi.NoteOn(r, 60, 0.8f);
            Render(e, Sr / 4);
            e.Midi.NoteOff(r, 60, relVel);
            Render(e, Sr / 10);
            return Rms(Render(e, Sr / 2));
        }
        double rSoft = RackTail(0.05f), rHard = RackTail(1f);
        yield return (Db(rHard) - Db(rSoft) > 6, $"release velocity reaches a Twin on an Instrument Rack chain ({Db(rSoft):0} / {Db(rHard):0} dB)");
        double soft = Tail(0.05f), hard = Tail(1f), none = Tail(null);
        yield return (Db(hard) - Db(soft) > 6 && Math.Abs(Db(none) - Db(soft)) < 3,
            $"release velocity drives a route: a hard release rings longer ({Db(soft):0} / {Db(hard):0} dB; no velocity {Db(none):0} dB)");

        const int N = Sr * 3;
        float[] first;
        using (var e = new Nota.Engine.Engine()) { e.Transport.SetBpm(120); var t = AddTwin(e); Rich(e, t); first = Take(e, N); }
        float[] again;
        using (var e = new Nota.Engine.Engine()) { e.Transport.SetBpm(120); var t = AddTwin(e); Rich(e, t); again = Take(e, N, block: 333); }
        yield return (Rms(first) > 1e-3 && Diff(first, again) == 0, $"SC-008: a project with drift, Random, FX and the sequencer renders identically twice (maxdiff {Diff(first, again):G3})");

        // Save / load: the reloaded project renders the same.
        string dir = Path.Combine(Path.GetTempPath(), "nota-twin-" + Guid.NewGuid().ToString("N"));
        try
        {
            var transport = new TransportState(120.0, 1.0, false, false);
            using (var e = new Nota.Engine.Engine()) { e.Transport.SetBpm(120); var t = AddTwin(e); Rich(e, t); ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), dir, e.Audio); }
            using var r = new Nota.Engine.Engine();
            var warn = ProjectService.Apply(ProjectService.Load(dir), r.Project(), dir);
            r.Transport.SetBpm(120);
            var back = Take(r, N);
            yield return (warn.Count == 0 && Diff(first, back) == 0, $"SC-008: after save / load the project renders identically ({warn.Count} warnings, maxdiff {Diff(first, back):G3})");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }

        // Another sample rate: the patch sounds the same, and coming back renders identically.
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); var t = AddTwin(e); Rich(e, t);
            var hi = Take(e, N * 2, 96000);
            Settle(e, 96000);
            var back = Take(e, N);
            double dl = Db(Rms(hi)) - Db(Rms(first));
            yield return (hi.All(float.IsFinite) && Math.Abs(dl) < 1.0 && Diff(first, back) == 0,
                $"at 96 kHz the patch sounds the same ({dl:+0.00;-0.00} dB), and back at 48 kHz it renders identically (maxdiff {Diff(first, back):G3})");
        }

        // Freeze: the frozen audio is the live render.
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); var t = AddTwin(e); Rich(e, t);
            var live = Take(e, N);
            Settle(e);
            e.Transport.Stop(); e.Transport.SetLoop(false, 0, 0); e.Transport.SetMetronome(false); e.Transport.Stop();
            long total = t.BeginFreeze(6.0);
            e.Transport.Stop(); e.Transport.Seek(0); e.Transport.Play();
            var chunk = new float[4096 * 2];
            for (long rem = total; rem > 0;) { int m = (int)Math.Min(4096, rem); e.RenderOffline(chunk, m, sampleRate: null); rem -= m; }
            e.Transport.Stop(); t.EndFreeze();
            Settle(e);
            var frozen = Take(e, N);
            yield return (t.IsFrozen && Diff(live, frozen) < 1e-4, $"a frozen Twin plays its live render (maxdiff {Diff(live, frozen):G3})");
        }

        // Copy / paste the instrument, and a Twin on an Instrument Rack chain duplicated with its track.
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); var t = AddTwin(e); Rich(e, t);
            var dst = e.Tracks.AddInstrument();
            bool copied = t.Devices.CopyDevices(Array.Empty<int>(), true, Array.Empty<int>()) == 1;
            dst.Devices.PasteDevices(-1, -1, out _);
            bool same = dst.Devices.InstrumentKind == 18 && dst.Devices.GetPluginState(-1).SequenceEqual(t.Devices.GetPluginState(-1));
            yield return (copied && same, "copy / paste of a Twin brings both parts, both sides, the matrix, the effects and the patterns");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var ir = rack.Rack;
            bool set = ir.AddChain(18) == 0 && ir.GetChainInstrumentKind(0) == 18; // a new rack starts empty
            int ci = -1;
            for (int i = 0; i < ir.GetChainInstrumentParameterCount(0); i++) if (ir.GetChainInstrumentParameterId(0, i) == "lo.b.ldcut") ci = i;
            if (ci >= 0) ir.SetChainInstrumentParameter(0, ci, 0.123f);
            var dup = e.Tracks.Duplicate(rack);
            bool kept = set && ci >= 0 && dup is not null && dup.Rack.GetChainInstrumentKind(0) == 18 && Math.Abs(dup.Rack.GetChainInstrumentParameter(0, ci) - 0.123f) < 1e-6;
            e.Midi.NoteOn(rack, 60, 0.8f);
            var rb = Render(e, Sr / 2);
            yield return (kept && Rms(rb) > 1e-3 && rb.All(float.IsFinite),
                $"a Twin on an Instrument Rack chain plays, and duplicating the track keeps its side B ({Db(Rms(rb)):0} dB)");
        }
    }

    // specs/100: a Pattern lane drawn on the bar where the playing pattern ends starts the new
    // pattern on that bar. Pattern 1 sounds on its first step, pattern 2 only on its ninth; the
    // lane jumps to pattern 2 on bar 3 (beat 8). Read at the block start — 441-frame blocks put
    // one just before beat 8 — pattern 1 played bar 3's downbeat and pattern 2 queued to bar 4.
    private static IEnumerable<(bool, string)> PatternLaneChecks()
    {
        var p0 = Enumerable.Range(0, 16).Select(i => i == 0 ? "C3:100:25%" : ".").ToArray();
        var p1 = Enumerable.Range(0, 16).Select(i => i == 8 ? "C3:100:25%" : ".").ToArray();
        var (e, t) = SeqRig(120, p0);
        using (e)
        {
            TwinPatterns.WritePattern(Edit(t), 1, p1);
            int lane = t.Automation.AddPluginLane(-1, "seq.pattern");
            t.Automation.SetPoints(lane, new[] { new AutomationPoint(0, 0f), new AutomationPoint(8, 0f), new AutomationPoint(8, 1f / 7f) });
            var on = Onsets(Roll(e, 7.5, 441), 2000);
            double spb = Sr / 2.0;
            bool Near(double beat) => on.Any(x => Math.Abs(x - beat * spb) < 64);
            yield return (Near(0) && Near(4) && !Near(8) && Near(10) && Near(14),
                $"a Twin Pattern lane on a bar line starts the new pattern on that bar (onsets at beats {string.Join(", ", on.Select(x => (x / spb).ToString("0.##")))})");
            yield return (t.Devices.GetPluginParameterSteps(-1, Pi(t, "seq.pattern")) == 8 && t.Devices.GetPluginParameterStepText(-1, Pi(t, "seq.pattern"), 1) == "2",
                "the Twin Pattern lane has eight levels named 1–8");
        }
        // The Rate changes 1/16 → 1/32 in the block that holds beat 8, where the Pattern lane jumps
        // too: the pattern is sampled on the new grid whichever lane was added first.
        foreach (bool patternFirst in new[] { true, false })
        {
            var (re, rt) = SeqRig(120, p0);
            using (re)
            {
                TwinPatterns.WritePattern(Edit(rt), 1, p1);
                void PatternLane() { int l = rt.Automation.AddPluginLane(-1, "seq.pattern"); rt.Automation.SetPoints(l, new[] { new AutomationPoint(0, 0f), new AutomationPoint(8, 0f), new AutomationPoint(8, 1f / 7f) }); }
                void RateLane() { int l = rt.Automation.AddPluginLane(-1, "seq.rate"); rt.Automation.SetPoints(l, new[] { new AutomationPoint(0, 0.6f), new AutomationPoint(7.99, 0.6f), new AutomationPoint(7.99, 1f) }); }
                if (patternFirst) { PatternLane(); RateLane(); } else { RateLane(); PatternLane(); }
                var on = Onsets(Roll(re, 5.0, 441), 2000);
                double spb = Sr / 2.0;
                bool Near(double beat) => on.Any(x => Math.Abs(x - beat * spb) < 64);
                yield return (!Near(8) && Near(9),
                    $"with the Rate also changing, the Pattern lane switches on the bar ({(patternFirst ? "Pattern" : "Rate")} lane added first; onsets at beats {string.Join(", ", on.Select(x => (x / spb).ToString("0.##")))})");
            }
        }
    }

    private static IEnumerable<(bool, string)> SequencerChecks()
    {
        // Edits are undo steps; the state carries the patterns.
        using (var e = new Nota.Engine.Engine())
        {
            var t = AddTwin(e);
            e.History.Clear();
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.AddStepNote, 3 << 8 | 60, 0.7f);
            var after = TwinPatterns.FromState(t.Devices.GetPluginState(-1))!;
            bool added = after[0].Steps[3].Notes.SequenceEqual(new[] { 60 }) && after[0].Steps[3].Velocity == 89;
            bool undone = e.History.Undo() && TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0].Steps[3].IsRest && !e.History.CanUndo;
            bool redone = e.History.Redo() && TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0].Steps[3].Notes.Count == 1;
            yield return (added && undone && redone, "a pattern edit is one undo step, and redo brings it back");
            string err = TwinPatterns.WritePattern(Edit(t), 2, new[] { "C3 E3 G3:100:50%", ".", "A2:90:tie", "A2:90:25%" });
            var t2 = AddTwin(e);
            t2.Devices.SetPluginState(-1, t.Devices.GetPluginState(-1));
            var p2 = TwinPatterns.FromState(t2.Devices.GetPluginState(-1))![2];
            yield return (err == "" && p2.Length == 4 && TwinPatterns.StepText(p2.Steps[0]) == "C3 E3 G3:100:50%" && p2.Steps[1].IsRest
                          && p2.Steps[2].Gate == TwinPatterns.GateTie,
                $"patterns round-trip through the text form and the state ({TwinPatterns.StepText(p2.Steps[0])} | {TwinPatterns.StepText(p2.Steps[2])})");
        }

        // SC-009: over 64 bars, at 60, 120 and 200 BPM, every 1/16 step lands within one sample
        // of the grid (onsets found while rendering, so the long runs keep no audio). A square
        // wave, not noise: its first sample is never near zero, so the detector can't be late.
        var rows = Enumerable.Repeat("C4:100:25%", 16).ToArray();
        foreach (int bpm in new[] { 60, 120, 200 })
        {
            var (e, t) = SeqRig(bpm, rows, (_, y) => { P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.o1level", 1f); P(y, "lo.a.o1wave", 1f); });
            using (e)
            {
                double spb = 60.0 * Sr / bpm;
                long frames = (long)Math.Ceiling(64 * 4 * spb) - 1;
                var tmp = new float[512 * 2];
                long first = -1, worst = 0, count = 0, quiet = 64;
                e.Transport.Seek(0); e.Transport.Play();
                for (long done = 0; done < frames;)
                {
                    int m = (int)Math.Min(512, frames - done);
                    e.RenderOffline(tmp, m, Sr);
                    for (int i = 0; i < m; i++)
                    {
                        bool loud = Math.Abs(tmp[2 * i]) > 1e-7f || Math.Abs(tmp[2 * i + 1]) > 1e-7f;
                        if (loud && quiet >= 64)
                        {
                            long at = done + i;
                            if (first < 0) first = at;
                            long expect = first + (long)Math.Ceiling(count * 0.25 * spb - 1e-6);
                            worst = Math.Max(worst, Math.Abs(at - expect));
                            count++;
                        }
                        quiet = loud ? 0 : quiet + 1;
                    }
                    done += m;
                }
                yield return (count == 64 * 16 && worst <= 1, $"SC-009: at {bpm} BPM, 64 bars of 1/16 steps land on the grid ({count} onsets, worst {worst} sample off)");
            }
        }

        // The same at any block size; a stop releases everything.
        {
            var (e1, t1) = SeqRig(120, new[] { "C3 G3:100:60%", "E3:80:tie", "E3:80:30%", "." });
            var (e2, _) = SeqRig(120, new[] { "C3 G3:100:60%", "E3:80:tie", "E3:80:30%", "." });
            using (e1) using (e2)
            {
                var a = Roll(e1, 2.0, 512);
                var b = Roll(e2, 2.0, 77);
                double md = 0;
                for (int i = 0; i < a.Length; i++) md = Math.Max(md, Math.Abs(a[i] - b[i]));
                yield return (Rms(a) > 1e-3 && md == 0, $"a running pattern renders bit-identically at blocks of 512 and 77 (max diff {md:G3})");
                e1.Transport.Stop();
                var tail = new float[Sr / 2 * 2];
                e1.RenderOffline(tail, Sr / 2, Sr);
                yield return (t1.ActiveVoiceCount == 0 && Rms(tail, Sr / 4) < 1e-5, $"stopping the transport releases the sequencer's notes ({t1.ActiveVoiceCount} voices)");
            }
        }

        // Step record: a chord held and lifted is one step; the cursor moves on.
        using (var e = new Nota.Engine.Engine())
        {
            var t = AddTwin(e);
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.StepRecordArm, 1);
            var blk = new float[512 * 2];
            foreach (var nv in new[] { 48, 52, 55 }) e.Midi.NoteOn(t, nv, 0.9f);
            e.RenderOffline(blk, 512, Sr);
            foreach (var nv in new[] { 48, 52, 55 }) e.Midi.NoteOff(t, nv);
            e.RenderOffline(blk, 512, Sr);
            e.Midi.NoteOn(t, 60, 0.5f); e.RenderOffline(blk, 512, Sr); e.Midi.NoteOff(t, 60); e.RenderOffline(blk, 512, Sr);
            e.History.Clear();
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.StepRecordPoll);
            var pat = TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0];
            bool rec = pat.Steps[0].Notes.OrderBy(x => x).SequenceEqual(new[] { 48, 52, 55 }) && pat.Steps[1].Notes.SequenceEqual(new[] { 60 });
            var sc = new float[32];
            t.ReadInstrumentScope(sc);
            yield return (rec && sc[24] == 2, $"step record: a held chord becomes one step and the cursor moves on (cursor {sc[24]}; steps {TwinPatterns.StepText(pat.Steps[0])} | {TwinPatterns.StepText(pat.Steps[1])})");
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.StepRecordArm, 0);
        }

        // A held key transposes the pattern from its first note.
        {
            var (e, _) = SeqRig(120, Enumerable.Repeat("C3:100:80%", 8).ToArray(), (_, y) => { P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.6f); });
            var (f, u) = SeqRig(120, Enumerable.Repeat("C3:100:80%", 8).ToArray(), (_, y) => { P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.6f); });
            using (e) using (f)
            {
                var plain = Roll(e, 1.0);
                var moved = Roll(f, 1.0, 512, b => { if (b == 2) f.Midi.NoteOn(u, 52, 0.8f); });
                yield return (At(moved, 164.81, Sr / 2) > 4 * At(plain, 164.81, Sr / 2) && At(moved, 130.81, Sr / 2) < 0.5 * At(plain, 130.81, Sr / 2),
                    "holding E3 transposes a C3 pattern to E3 (the key itself doesn't sound)");
            }
        }

        // The arpeggiator walks the held chord, one note at a time, two octaves up.
        {
            var (e, t) = SeqRig(120, new[] { "." }, (_, y) => { P(y, "seq.kind", 1f); P(y, "arp.oct", 1f / 3f); P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.7f); });
            using (e)
            {
                int most = 0;
                var o = Roll(e, 2.0, 512, b =>
                {
                    if (b == 1) foreach (var nv in new[] { 48, 52, 55 }) e.Midi.NoteOn(t, nv, 0.8f);
                    if (b > 4) most = Math.Max(most, t.ActiveVoiceCount);
                });
                yield return (Rms(o, Sr / 2) > 1e-3 && most <= 2 && At(o, 261.63, Sr / 2) > 0.1 * At(o, 130.81, Sr / 2),
                    $"the arpeggiator plays the held chord a note at a time over two octaves (≤ {most} voices sounding)");
            }
        }

        // A motion lane on the Morph moves the sound step by step; recording the lane pauses it.
        {
            var rowsM = Enumerable.Repeat("C3:100:80%", 8).ToArray();
            void Lane(Track y, bool arm)
            {
                P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.3f); P(y, "lo.b.ldcut", 0.95f);
                TwinPatterns.Do(Edit(y), TwinPatterns.Act.MotionTarget, 0 << 16 | Pi(y, "lo.morph"));
                for (int k = 0; k < 8; k++) TwinPatterns.Do(Edit(y), TwinPatterns.Act.MotionSet, 0 << 8 | k, k % 2);
                if (arm) TwinPatterns.Do(Edit(y), TwinPatterns.Act.MotionRecordArm, 0);
            }
            var (a, _) = SeqRig(120, rowsM, (_, y) => { P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.3f); P(y, "lo.b.ldcut", 0.95f); });
            var (b, _) = SeqRig(120, rowsM, (_, y) => Lane(y, false));
            var (c, _) = SeqRig(120, rowsM, (_, y) => Lane(y, true));
            using (a) using (b) using (c)
            {
                var plain = Roll(a, 1.0);
                var moving = Roll(b, 1.0);
                var paused = Roll(c, 1.0);
                yield return (Diff(plain, moving) > 0.01 && Diff(plain, paused) == 0,
                    $"a motion lane on the Morph moves the sound; while the lane records, its playback pauses (diff {Diff(plain, paused):G3})");
            }
        }
        // A motion lane can play the expression pad too (FR-063): Pad X → the ladder cutoff.
        {
            var rowsP = Enumerable.Repeat("C3:100:80%", 8).ToArray();
            void Rig(Track y, bool lane)
            {
                P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.4f);
                TwinMatrix.Add(Edit(y), Array.IndexOf(TwinMatrix.Sources, "Pad X"), TwinMatrix.DestinationOfSide("ldcut"), 0.5f, 0.5f);
                if (!lane) return;
                TwinPatterns.Do(Edit(y), TwinPatterns.Act.MotionTarget, 0 << 16 | Pi(y, "padx"));
                for (int k = 0; k < 8; k++) TwinPatterns.Do(Edit(y), TwinPatterns.Act.MotionSet, 0 << 8 | k, k % 2);
            }
            var (a, _) = SeqRig(120, rowsP, (_, y) => Rig(y, false));
            var (b, tb) = SeqRig(120, rowsP, (_, y) => Rig(y, true));
            using (a) using (b)
            {
                var still = Roll(a, 1.0);
                var played = Roll(b, 1.0);
                yield return (Diff(still, played) > 0.01 && Math.Abs(G(tb, "padx") - 0.5f) < 1e-6,
                    "a motion lane on Pad X plays the pad's routes step by step and leaves the pad itself where it is");
            }
        }

        // Presets that play: the factory ones with the sequencer or the arpeggiator bring their pattern.
        {
            var cat = new FactoryPresetCatalog();
            var seqPresets = cat.All().Where(p => p.IsInstrument && p.BuiltinKind == 18 && cat.Document(p.Id)!.NamedParams!.TryGetValue("seq.on", out var on) && on > 0.5f).ToList();
            using var pe = new Nota.Engine.Engine();
            var pt = AddTwin(pe);
            var ms = seqPresets.First(p => p.DisplayName == "Morph Sequence");
            var samples = new SampleProvenance(pe.Tracks);
            bool brings = cat.ApplyInPlace(pt, pe.History, samples, ms.Id, -1) == ""
                          && TwinPatterns.FromState(pt.Devices.GetPluginState(-1))![0] is { Length: 8 } mp && mp.Lanes[0].Target == Pi(pt, "lo.morph");
            yield return (seqPresets.Count >= 8 && brings, $"≥ 8 factory presets play the sequencer or the arpeggiator ({seqPresets.Count}), and a preset brings its pattern and motion lane");
            P(pt, "lo.b.o2wave", 0.4f);
            var doc = PresetService.Capture(pt, pe.Audio, samples, -1, "Mine")!;
            var pu = AddTwin(pe);
            PresetService.ApplyInPlace(doc, pu, pe.History, samples, -1);
            yield return (TwinPatterns.FromState(pu.Devices.GetPluginState(-1))![0].Length == 8, "a user preset keeps the patterns");
            var mcp = new Nota.Mcp.Tools.TwinTools(pe.Tracks, pe.History, new SyncDispatch(), new NoRefresh());
            pe.History.Clear();
            string set = mcp.SetTwinPattern(pu.Id, "C3 E3:100:50% | . | G3:80:tie | G3:80:30%", 3).Result;
            var got = mcp.GetTwinPattern(pu.Id, 3).Result!;
            bool oneUndo = pe.History.Undo() && mcp.GetTwinPattern(pu.Id, 3).Result!.Length == 16 && !pe.History.CanUndo;
            string bad = mcp.SetTwinPattern(pu.Id, "C3 | H9").Result;
            yield return (set == "pattern 3: 4 steps" && got.Rows.SequenceEqual(new[] { "C3 E3:100:50%", ".", "G3:80:tie", "G3:80:30%" }) && got.SequencerOn
                          && oneUndo && bad.StartsWith("error: row 2"),
                $"MCP set_twin_pattern / get_twin_pattern round-trip a pattern in one undo step ({set} | {bad})");
        }

        // "To clip": the pattern as a MIDI clip plays like the sequencer did.
        {
            var rowsC = new[] { "C3 G3:110:50%", ".", "E3:80:tie", "E3:80:40%", "A2:100:75%", ".", "G3:70:50%", "." };
            var (e, _) = SeqRig(120, rowsC, (_, y) => { P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.6f); });
            var (f, u) = SeqRig(120, rowsC, (_, y) => { P(y, "lo.a.o1level", 1f); P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.ldcut", 0.6f); });
            using (e) using (f)
            {
                var live = Roll(e, 1.0);
                f.History.Clear();
                int clip = TwinPatterns.ToClip(Edit(u), 0, 0.0);
                bool off = G(u, "seq.on") < 0.5f;
                var fromClip = Roll(f, 1.0);
                double d = Math.Abs(Db(Rms(live)) - Db(Rms(fromClip)));
                yield return (clip >= 0 && off && Diff(live, fromClip) == 0,
                    $"SC-009: \"To clip\" writes the pattern as a clip that renders identically (maxdiff {Diff(live, fromClip):G3}, level {d:0.00} dB) and turns the sequencer off");
                yield return (f.History.Undo() && G(u, "seq.on") > 0.5f, "undoing \"To clip\" removes the clip and turns the sequencer back on");
            }
        }
    }

    // ---- fixes from the PR review (#406) -------------------------------------------------------
    private static IEnumerable<(bool, string)> ReviewChecks()
    {
        const int MorphDst = 1; // TwinMatrix's virtual destinations: None, Morph, …
        int Src(string name) => Array.IndexOf(TwinMatrix.Sources, name);

        // A queued pattern starts on its first step, whatever the length of the one before it;
        // picking the playing pattern again before the switch cancels it.
        (List<(int Pat, int Step, int Pend)> Log, Nota.Engine.Engine E) Patterns(Action<Track, int> atBlock)
        {
            var (e, t) = SeqRig(120, Enumerable.Repeat("C4:100:25%", 16).ToArray());
            TwinPatterns.WritePattern(Edit(t), 1, Enumerable.Repeat("E4:100:25%", 24).ToArray());
            P(t, "seq.pattern", 0f);
            var log = new List<(int, int, int)>();
            var sc = new float[32];
            var tmp = new float[64 * 2];
            e.Transport.Seek(0); e.Transport.Play();
            for (int b = 0; b < Sr * 3 / 64; b++)
            {
                atBlock(t, b);
                e.RenderOffline(tmp, 64, Sr);
                t.ReadInstrumentScope(sc);
                log.Add(((int)sc[1], (int)sc[0], (int)sc[2]));
            }
            return (log, e);
        }
        {
            var (log, e) = Patterns((y, b) => { if (b == 10) P(y, "seq.pattern", 1 / 7f); });
            using (e)
            {
                int first = log.FindIndex(l => l.Pat == 1);
                yield return (first > 0 && log[first].Step == 0,
                    $"a queued pattern of another length starts on its first step (16 → 24 steps: step {(first > 0 ? log[first].Step + 1 : -1)})");
            }
        }
        {
            // Pattern 2 asked for while step 1 plays, the playing one picked back before step 3.
            var (log, e) = Patterns((y, b) => { if (b == 10) P(y, "seq.pattern", 1 / 7f); if (b == 150) P(y, "seq.pattern", 0f); });
            using (e)
                yield return (log[140].Pend == 1 && log.All(l => l.Pat == 0) && log[^1].Pend == -1,
                    "picking the playing pattern again cancels the queued one");
        }

        // The arpeggiator drops the pattern's motion: a motion lane on the cutoff stops overriding the knob.
        {
            var (e, t) = SeqRig(120, Enumerable.Repeat("C4:100:90%", 16).ToArray(), (_, y) => { P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.o1level", 1f); });
            using (e)
            {
                TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionTarget, Pi(t, "lo.a.ldcut"));
                for (int k = 0; k < 16; k++) TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionSet, k, 0f); // the lane closes the filter
                P(t, "lo.a.ldcut", 1f);
                var tmp = new float[512 * 2];
                e.Transport.Seek(0); e.Transport.Play();
                for (int b = 0; b < 20; b++) e.RenderOffline(tmp, 512, Sr);
                P(t, "seq.kind", 1f); // to the arpeggiator, a held chord
                e.Midi.NoteOn(t, 60, 0.8f);
                Roll2(e, Sr / 2);
                double open = Rms(Roll2(e, Sr / 2));
                yield return (Db(open) > -40, $"switching to the arpeggiator drops the pattern's motion lane (open cutoff: {Db(open):0} dB)");
            }
        }
        float[] Roll2(Nota.Engine.Engine e, int frames) { var o = new float[frames * 2]; var tmp = new float[512 * 2]; for (int d = 0; d < frames;) { int m = Math.Min(512, frames - d); e.RenderOffline(tmp, m, Sr); Array.Copy(tmp, 0, o, d * 2, m * 2); d += m; } return o; }

        // A held chord follows Pan (it used to keep its note-on pan).
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            P(t, "lo.a.drift", 0f); P(t, "lo.a.spread", 0f);
            Render(e, 512);
            e.Midi.NoteOn(t, 60, 0.8f);
            var before = Render(e, Sr / 4);
            P(t, "lo.pan", 0f); // hard left
            Render(e, Sr / 10);
            var after = Render(e, Sr / 4);
            double balBefore = Db(Ch(before, 0)) - Db(Ch(before, 1)), balAfter = Db(Ch(after, 0)) - Db(Ch(after, 1));
            yield return (Math.Abs(balBefore) < 1 && balAfter > 20, $"a held note follows Pan (L − R: {balBefore:0.0} dB, then {balAfter:0} dB)");
        }

        // Osc 2 Low leaves the keyboard: the same pitch for C3 and C5.
        {
            double Hz(int note)
            {
                using var e = new Nota.Engine.Engine();
                var t = AddTwin(e);
                foreach (var (id, v) in new[] { ("lo.a.o1level", 0f), ("lo.a.o2level", 1f), ("lo.a.o2lo", 1f), ("lo.a.o2coarse", 1f), ("lo.a.ldcut", 1f), ("lo.a.drift", 0f) })
                    P(t, id, v);
                Render(e, 512);
                e.Midi.NoteOn(t, note, 0.8f);
                var st = Render(e, Sr);
                double best = 0, bestHz = 0;
                for (double hz = 20; hz < 400; hz += 0.5) { double a = At(st, hz, Sr / 4); if (a > best) { best = a; bestHz = hz; } }
                return bestHz;
            }
            double lo = Hz(48), hi = Hz(72);
            yield return (lo > 0 && Math.Abs(lo - hi) < 1.5, $"Osc 2 Low ignores the key: C3 and C5 both at {lo:0.0} / {hi:0.0} Hz");
        }

        // LFO 3's Symmetry and Curve reach the sound (a route from LFO 3 to the cutoff).
        {
            double Lfo3(float sym, float curve)
            {
                using var e = new Nota.Engine.Engine();
                var t = AddTwin(e);
                foreach (var (id, v) in new[] { ("lo.a.lfo3shape", 0.2f), ("lo.a.lfo3sym", sym), ("lo.a.lfo3curve", curve), ("lo.a.lfo3rate", 0.5f), ("lo.a.ldcut", 0.5f), ("lo.a.drift", 0f) })
                    P(t, id, v);
                TwinMatrix.Add(Edit(t), Src("LFO 3"), TwinMatrix.DestinationOfSide("ldcut"), 0.8f, 0.8f);
                Render(e, 512);
                e.Midi.NoteOn(t, 48, 0.8f);
                return Rms(Render(e, Sr));
            }
            double plain = Lfo3(0.5f, 0.5f), skew = Lfo3(0.95f, 0.5f), bent = Lfo3(0.5f, 1f);
            yield return (Math.Abs(Db(skew) - Db(plain)) > 0.1 && Math.Abs(Db(bent) - Db(plain)) > 0.1,
                $"LFO 3's Symmetry and Curve change the sound ({Db(plain):0.00} / {Db(skew):0.00} / {Db(bent):0.00} dB)");
        }

        // Seq gate is a live source: routed to the oscillator level, it opens the sound while steps play.
        {
            double Gated(bool route)
            {
                var (e, t) = SeqRig(120, Enumerable.Repeat("C4:100:90%", 16).ToArray(), (_, y) => { P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.o1level", 0f); });
                using (e)
                {
                    if (route) TwinMatrix.Add(Edit(t), Src("Seq gate"), TwinMatrix.DestinationOfSide("o1level"), 1f, 1f);
                    return Rms(Roll(e, 1.0));
                }
            }
            double off = Gated(false), on = Gated(true);
            yield return (Db(on) - Db(off) > 20, $"the Seq gate source moves its destination ({Db(off):0} dB without the route, {Db(on):0} dB with it)");
        }

        // A route that lives only on side B starts when a per-note Morph route takes the note to B.
        {
            double Note(bool bOnly)
            {
                using var e = new Nota.Engine.Engine();
                var t = AddTwin(e);
                P(t, "lo.morph", 0f); P(t, "lo.a.drift", 0f);
                TwinMatrix.Add(Edit(t), Src("Velocity"), MorphDst, 1f, 1f);
                if (bOnly) TwinMatrix.Add(Edit(t), Src("Velocity"), TwinMatrix.DestinationOfSide("o1level"), 0f, -1f);
                Render(e, 512);
                e.Midi.NoteOn(t, 60, 1f);
                return Rms(Render(e, Sr / 2));
            }
            double plain = Note(false), withB = Note(true);
            yield return (Db(plain) - Db(withB) > 20,
                $"a side-B-only route acts once the note morphs to B ({Db(plain):0} dB, {Db(withB):0} dB with the B route closing Osc 1)");
        }

        // Release velocity survives the sustain pedal.
        {
            double Pedal(float relVel)
            {
                using var e = new Nota.Engine.Engine();
                var t = AddTwin(e);
                P(t, "lo.a.aenvr", 0.25f);
                TwinMatrix.Add(Edit(t), Src("Release velocity"), TwinMatrix.DestinationOfSide("aenvr"), 1f, 1f);
                Render(e, 512);
                e.Midi.NoteOn(t, 60, 0.8f);
                e.Midi.SendController(t, 64, 1f);
                Render(e, Sr / 4);
                e.Midi.NoteOff(t, 60, relVel);
                Render(e, Sr / 10);
                e.Midi.SendController(t, 64, 0f);
                Render(e, Sr / 10);
                return Rms(Render(e, Sr / 2));
            }
            double soft = Pedal(0.05f), hard = Pedal(1f);
            yield return (Db(hard) - Db(soft) > 6, $"release velocity is kept while the pedal holds the note ({Db(soft):0} / {Db(hard):0} dB)");
        }

        // A preset's patterns undo with the preset.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e); var src = AddTwin(e);
            TwinPatterns.WritePattern(Edit(src), 0, new[] { "C3", "E3", "G3" });
            var samples = new SampleProvenance(e.Tracks);
            var doc = PresetService.Capture(src, e.Audio, samples, -1, "Seq")!;
            e.History.Clear();
            PresetEdit.Apply(t, e.Mixer, e.History, PresetSurfaceKind.Instrument, -1, "", "Seq",
                () => PresetService.ApplyInPlace(doc, t, e.History, samples, -1));
            bool applied = TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0].Length == 3;
            bool undone = e.History.Undo() && TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0].Length == 16 && !e.History.CanUndo;
            yield return (applied && undone, "undoing a Twin preset brings the old patterns back with the old sound, in one step");
        }

        // On an Instrument Rack chain: the card's state reads the chain's Twin, and pattern edits undo.
        {
            using var e = new Nota.Engine.Engine();
            var r = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            r.Rack.AddChain(18);
            var px = r.Rack.GetChainInstrumentTarget(0)!.Instrument!.Edit();
            e.History.Clear();
            TwinPatterns.Do(px, TwinPatterns.Act.AddStepNote, 2 << 8 | 64, 0.7f);
            var read = TwinPatterns.FromState(px.CaptureState());
            bool reads = read is not null && read[0].Steps[2].Notes.SequenceEqual(new[] { 64 });
            bool undone = e.History.Undo() && TwinPatterns.FromState(px.CaptureState())![0].Steps[2].IsRest;
            yield return (reads && undone, "a Twin on a rack chain: its patterns read through the chain, and a pattern edit is an undo step");
        }

        // A filter whose sources move away fades out what it holds instead of stopping dead.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            foreach (var (id, v) in new[] { ("lo.a.drift", 0f), ("lo.a.o1bal", 1f), ("lo.a.route", 1f), ("lo.a.ldcut", 0.33f), ("lo.a.ldres", 0.45f),
                         ("lo.a.ldenv", 0.5f), ("lo.a.mmcut", 0f), ("lo.a.aenvr", 0.6f) })
                P(t, id, v);
            Render(e, 512);
            e.Midi.NoteOn(t, 48, 0.8f);
            Render(e, Sr / 4, 32);
            double before = Rms(Render(e, 256, 32));
            P(t, "lo.a.o1bal", 0f); // every source to the (closed) multimode: the ladder is unfed
            Render(e, 32, 32);
            double just = Rms(Render(e, 96, 32));
            double later = Rms(Render(e, Sr / 10, 32), Sr / 10 - 512);
            yield return (Db(just) - Db(before) > -15 && Db(later) < Db(just) - 15, // later: only the closed multimode's leak
                $"an unfed ladder fades what it holds ({Db(before):0} → {Db(just):0} dB just after, {Db(later):0} dB later)");
        }

        // Back to Single: Upper's held notes release instead of stopping dead.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            P(t, "mode", 0.5f); P(t, "lo.vol", 0f); P(t, "up.a.aenvr", 0.75f); P(t, "up.b.aenvr", 0.75f);
            Render(e, 512);
            e.Midi.NoteOn(t, 60, 0.8f);
            Render(e, Sr / 4);
            e.Midi.NoteOff(t, 60);
            P(t, "mode", 0f);
            Render(e, 1024);
            double tail = Rms(Render(e, Sr / 10));
            yield return (Db(tail) > -50, $"switching Layer to Single lets Upper's notes ring out ({Db(tail):0} dB 25 ms on)");
        }

        // A whole 64-step pattern written in one go undoes in one step, and the history before it stays.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            e.History.Clear();
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.AddStepNote, 0 << 8 | 60, 0.8f);
            TwinPatterns.WritePattern(Edit(t), 0, Enumerable.Range(0, 64).Select(i => i % 2 == 0 ? "C3 E3:100:50%" : "G3:90:40%").ToArray());
            bool written = TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0].Length == 64;
            bool back = e.History.Undo() && TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0] is { Length: 16 } p1 && p1.Steps[0].Notes.SequenceEqual(new[] { 60 });
            bool first = e.History.Undo() && TwinPatterns.FromState(t.Devices.GetPluginState(-1))![0].Steps[0].IsRest;
            yield return (written && back && first, "writing a 64-step pattern is one undo step, and the edit before it still undoes");
        }

        // On a rack chain: a side copy undoes (the chain's params have no undo target of their own),
        // and To clip refuses (the clip would play every chain).
        {
            using var e = new Nota.Engine.Engine();
            var r = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            r.Rack.AddChain(18);
            var px = r.Rack.GetChainInstrumentTarget(0)!.Instrument!.Edit();
            int a = Enumerable.Range(0, px.Count).First(i => px.Id(i) == "lo.a.ldcut");
            int b = Enumerable.Range(0, px.Count).First(i => px.Id(i) == "lo.b.ldcut");
            px.Set(a, 0.2f);
            px.Set(b, 0.8f);
            e.History.Clear();
            TwinSides.Apply(px, TwinSides.Edit.CopyAToB);
            bool copied = Math.Abs(px.Get(b) - 0.2f) < 1e-6;
            bool undone = e.History.Undo() && Math.Abs(px.Get(b) - 0.8f) < 1e-6;
            bool refused = TwinPatterns.ToClipBlock(px, 0) == TwinPatterns.ClipBlock.InRack && TwinPatterns.ToClip(px, 0, 0) == -1;
            yield return (copied && undone && refused, "a Twin on a rack chain: A → B undoes, To clip refuses");
        }

        // To clip: an empty motion step plays the knob, as the sequencer does.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            TwinPatterns.WritePattern(Edit(t), 0, new[] { "C3", "E3", "G3", "C4" });
            int pid = Pi(t, "lo.a.ldcut");
            P(t, "lo.a.ldcut", 0.6f);
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionTarget, pid);
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionSet, 0, 0.1f);
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionSet, 2, 0.9f);
            TwinPatterns.ToClip(Edit(t), 0, 0);
            var pts = t.Automation.GetPoints(t.Automation.AddPluginLane(-1, "lo.a.ldcut"));
            bool knob = pts.Any(p => Math.Abs(p.Beat - 0.25) < 1e-9 && Math.Abs(p.Value - 0.6f) < 1e-4);
            yield return (knob, $"To clip holds the knob's value on an empty motion step ({pts.Length} points)");
        }

        // To clip: a swung full gate that rings into the next step playing the same note ends at
        // that onset, as the live sequencer retriggers it there.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            TwinPatterns.WritePattern(Edit(t), 0, new[] { "C3", "C3:100:100%", "C3", "." });
            P(t, "seq.swing", 1f);
            int clip = TwinPatterns.ToClip(Edit(t), 0, 0);
            var ns = clip >= 0 ? t.Clips.GetNotes(clip).OrderBy(nv => nv.StartBeat).ToArray() : Array.Empty<MidiNote>();
            // Step 1 is swung to 0.375 with a 100 % gate (to 0.625); step 2 plays C3 again at 0.5.
            bool trimmed = ns.Length == 3 && Math.Abs(ns[1].StartBeat - 0.375) < 1e-9
                           && Math.Abs(ns[1].StartBeat + ns[1].LengthBeats - 0.5) < 1e-9
                           && ns.Zip(ns.Skip(1)).All(z => z.First.StartBeat + z.First.LengthBeats <= z.Second.StartBeat + 1e-9);
            yield return (trimmed, $"To clip ends a swung note at the next onset of the same pitch ({string.Join(" ", ns.Select(nv => $"{nv.StartBeat:0.###}+{nv.LengthBeats:0.###}"))})");
        }

        // Transport stopped: a held key runs the sequencer on its own clock (Seq from step 1, Arp over
        // the held chord); the last key up stops it, Latch / Hold keeps it going.
        foreach (bool arp in new[] { false, true })
        {
            var (e, t) = SeqRig(120, Enumerable.Repeat("C4:100:25%", 16).ToArray(),
                (_, y) => { P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.o1level", 1f); P(y, "lo.a.o1wave", 1f); if (arp) P(y, "seq.kind", 1f); });
            using (e)
            {
                Render(e, 512);
                double idle = Rms(Render(e, Sr / 2));
                foreach (var nv in arp ? new[] { 60, 64, 67 } : new[] { 62 }) e.Midi.NoteOn(t, nv, 0.8f);
                int steps = Onsets(Render(e, Sr)).Count; // 1 s at 120 BPM: 8 sixteenths
                foreach (var nv in arp ? new[] { 60, 64, 67 } : new[] { 62 }) e.Midi.NoteOff(t, nv);
                Render(e, Sr / 4);
                double after = Rms(Render(e, Sr / 2));
                P(t, arp ? "arp.hold" : "seq.latch", 1f);
                e.Midi.NoteOn(t, 62, 0.8f); Render(e, Sr / 4); e.Midi.NoteOff(t, 62);
                int latched = Onsets(Render(e, Sr)).Count;
                yield return (idle < 1e-6 && steps >= 7 && after < 1e-5 && latched >= 7,
                    $"transport stopped: a held key runs the {(arp ? "arpeggiator" : "sequencer")} ({steps} steps in 1 s), letting go stops it, {(arp ? "Hold" : "Latch")} keeps it ({latched})");
            }
        }

        // Latch switched off with no key down stops a key-run pattern; a key the sequencer didn't
        // take releases normally even while a transpose key is still held.
        {
            var (e, t) = SeqRig(120, Enumerable.Repeat("C4:100:25%", 16).ToArray(),
                (_, y) => { P(y, "lo.a.noiselevel", 0f); P(y, "lo.a.o1level", 1f); P(y, "seq.latch", 1f); });
            using (e)
            {
                Render(e, 512);
                e.Midi.NoteOn(t, 62, 0.8f); Render(e, Sr / 4); e.Midi.NoteOff(t, 62);
                int latched = Onsets(Render(e, Sr / 2)).Count;
                P(t, "seq.latch", 0f);
                Render(e, Sr / 4);
                double stopped = Rms(Render(e, Sr / 2));
                P(t, "seq.latch", 1f);
                e.Midi.NoteOn(t, 62, 0.8f); Render(e, Sr / 8);   // a transpose key held…
                P(t, "seq.on", 0f); Render(e, Sr / 8);
                e.Midi.NoteOn(t, 60, 0.8f); Render(e, Sr / 8);  // …then another key, the sequencer off
                e.Midi.NoteOff(t, 60);
                Render(e, Sr / 2);
                double after = Rms(Render(e, Sr / 4));
                yield return (latched >= 3 && stopped < 1e-5 && after < 1e-5,
                    $"Latch off stops a key-run pattern ({Db(stopped):0} dB), and a key the sequencer didn't take releases ({Db(after):0} dB)");
            }
        }

        // A per-note route to a part's effect follows the newest note: Velocity → Reverb Mix.
        {
            double Tail(float vel)
            {
                using var e = new Nota.Engine.Engine();
                var t = AddTwin(e);
                foreach (var (id, v) in new[] { ("lo.a.revon", 1f), ("lo.a.revmix", 0f), ("lo.a.revsize", 0.9f), ("lo.a.aenvr", 0.1f) })
                    P(t, id, v);
                TwinMatrix.Add(Edit(t), Src("Velocity"), TwinMatrix.DestinationOfSide("revmix"), 1f, 1f);
                Render(e, 512);
                e.Midi.NoteOn(t, 60, vel);
                Render(e, Sr / 2);
                e.Midi.NoteOff(t, 60);
                Render(e, Sr / 4);
                return Rms(Render(e, Sr / 2));
            }
            double soft = Tail(0.05f), hard = Tail(1f);
            yield return (Db(hard) - Db(soft) > 6, $"a per-note route reaches the part's effect: Velocity → Reverb Mix ({Db(soft):0} / {Db(hard):0} dB tail)");
        }

        // To clip: refuses what a clip can't play as the sequencer does; keeps automation outside the clip;
        // a stepped lane holds each value up to the next (swung) step, a smooth one glides on to the first.
        {
            using var e = new Nota.Engine.Engine();
            var t = AddTwin(e);
            TwinPatterns.WritePattern(Edit(t), 0, new[] { "C3", "E3", "G3", "C4" });
            P(t, "mode", 0.5f); P(t, "seq.target", 0.5f); // Layer, the sequencer on Upper
            bool refused = TwinPatterns.ToClipBlock(Edit(t), 0) == TwinPatterns.ClipBlock.LayerOnePart && TwinPatterns.ToClip(Edit(t), 0, 0) == -1;
            P(t, "mode", 0f);
            int pid = Pi(t, "lo.a.ldcut");
            int li = t.Automation.AddPluginLane(-1, "lo.a.ldcut");
            t.Automation.SetPoints(li, new[] { new AutomationPoint(32, 0.2f), new AutomationPoint(36, 0.9f) });
            TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionTarget, pid);
            for (int k = 0; k < 4; k++) TwinPatterns.Do(Edit(t), TwinPatterns.Act.MotionSet, k, k / 3f);
            P(t, "seq.swing", 1f);
            int clip = TwinPatterns.ToClip(Edit(t), 0, 0);
            var pts = t.Automation.GetPoints(li);
            bool kept = pts.Any(p => p.Beat == 32 && Math.Abs(p.Value - 0.2f) < 1e-6) && pts.Any(p => p.Beat == 36);
            bool ordered = pts.Zip(pts.Skip(1)).All(z => z.First.Beat <= z.Second.Beat);
            // Step 1 (odd) is swung late by half a step: step 0's value holds until just before it.
            double sb = 0.25, on1 = sb + 0.5 * sb;
            bool held = pts.Any(p => Math.Abs(p.Beat - (on1 - 1e-4)) < 1e-6 && p.Value == 0f) && !pts.Any(p => p.Beat > sb * 0.999 && p.Beat < on1 - 1e-3 && p.Value != 0f);
            yield return (refused && clip >= 0 && kept && ordered && held,
                $"To clip refuses a Layer pattern on one part, keeps the lane's other points and holds stepped motion to the swung next step ({pts.Length} points)");
        }
    }

    private static double Diff(float[] x, float[] y) { double d = 0; for (int i = 0; i < Math.Min(x.Length, y.Length); i++) d = Math.Max(d, Math.Abs(x[i] - y[i])); return d; }

    // How far apart two onset lists are (the largest gap between matched onsets, in samples).
    private static int Diff2(List<int> a, List<int> b)
    {
        if (a.Count != b.Count) return int.MaxValue;
        int w = 0;
        for (int i = 0; i < a.Count; i++) w = Math.Max(w, Math.Abs(a[i] - b[i]));
        return w;
    }
}
