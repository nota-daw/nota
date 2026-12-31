// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The MIDI effects' pages (specs/114, redrawn in specs/163): the notes a device makes of the ones
// that come in, as its parameters say. What it leaves to chance is drawn as a range, never as notes
// it has not played.

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    private static void Arp(DisplayContext c, LedFrame f)
    {
        // Two beats of a held triad: how fast the notes come, how long each is, over how many octaves.
        const double beats = 2;
        int octaves = Math.Clamp((int)Math.Round(c.P.Num("Octaves", 1)), 1, 8), notes = 3 * octaves, transpose = (int)c.P.Num("Transpose");
        bool sync = c.P.On("Sync");
        double hz = Math.Max(0.1, c.P.Hz("FreeRate")), bpm = Math.Max(1, c.Transport.Bpm);
        double step = sync ? DivisionBeats(c.P.Txt("Rate")) : bpm / 60 / hz, w = Math.Max(1.2, step / beats * (GraphEnd + 1));
        double gate = Math.Max(0.05, c.P.N("Gate") * 2), swing = c.P.Num("Swing") * w;
        for (int b = 0; b <= 8; b++) f.VLine(b * GraphEnd / 8.0, b % 4 == 0 ? L : B - 1, B, Widgets.Grid);
        double rows = Math.Max(notes + 2, 8), shift = transpose / 24.0 * 8;
        int i = 0;
        for (double x = 0; x <= GraphEnd; x += w, i++)
        {
            double y = B - 5 - (i % notes + 0.5) * (B - L - 10) / rows - shift, at = x + (i % 2 == 1 ? swing : 0);
            if (at > GraphEnd) break;
            f.Rect(at, Math.Clamp(y, L, B - 2), Math.Max(1, Math.Min(w * Math.Min(gate, 1.6) - 0.5, GraphEnd - at + 1)), 2,
                i % 3 == 0 ? Widgets.Hot : Widgets.Mark);
        }
        Side(c, f, SideAt, ("GATE", "Gate"), ("OCTAVES", "Octaves"), ("TRANSP", "Transpose"), (sync ? "SWING" : "FREE HZ", sync ? "Swing" : "FreeRate"));
    }

    private static void Chord(DisplayContext c, LedFrame f)
    {
        var (played, _) = c.MidiLast();
        int root = played >= 0 ? played : 60, turned = -1;
        var notes = new List<int> { root };
        for (int v = 1; v <= 6; v++)
        {
            string voice = "Voice " + Int(v);
            bool hot = c.IsTurning(voice);
            if (!c.P.On("On " + Int(v)) && !hot) continue;
            int note = root + (int)Math.Round(c.P.Num(voice));
            notes.Add(note);
            if (hot) turned = note;
        }
        // The turned voice alone is brightest; the others stay on the keys as marks.
        var lit = turned >= 0 ? new HashSet<int> { turned } : [.. notes];
        Widgets.Keyboard(f, (root / 12 - 1) * 12, 3, lit, new HashSet<int>(notes), 0, 127, LedFrame.Top + 13);
        f.Text(LedFrame.Fit(string.Join(" ", notes.Distinct().Order().Select(n => Widgets.NoteName(n))), 78), 0, L, turned >= 0 ? Widgets.Mark : Widgets.Hot);
        // How the notes follow one another, and how far that may vary.
        int level = Lit(c, "Strum", "Spread");
        double strum = c.P.N("Strum"), spread = c.P.N("Spread");
        for (int i = 0; i < 4; i++)
        {
            double x = 82 + i * (2 + strum * 11);
            if (spread > 0.02) f.HLine(x - spread * 4, x + 1 + spread * 4, L + 8, level - 3);
            f.Rect(x, L + 5 - i * 1.5, 2, 3, level);
        }
    }

    private static void Scale(DisplayContext c, LedFrame f)
    {
        var (root, mask) = ScaleInEffect(c);
        double lo = c.P.Raw("Range Low", 0), hi = c.P.Raw("Range High", 127);
        int transpose = (int)Math.Round(c.P.Raw("Transpose"));
        var allowed = new HashSet<int>();
        for (int note = 48; note < 72; note++)
            if ((mask >> ((note - transpose - root) % 12 + 12) % 12 & 1) != 0) allowed.Add(note);
        var (played, given) = c.MidiLast();
        Widgets.Keyboard(f, 48, 2, given >= 0 ? new HashSet<int> { given } : new HashSet<int>(), allowed, 0, 127, L + 12);
        f.Text(given >= 0 ? Widgets.NoteName(played) + ">" + Widgets.NoteName(given) : NoteNames[root] + " " + LedFrame.Fit(c.P.Txt("Scale"), 40), 0, L, Lit(c, "Root", "Scale"));
        if (transpose != 0) f.Text((transpose > 0 ? "+" : "") + Int(transpose), 56, L, Lit(c, "Transpose"));
        // All 128 notes as a line, the range that is tuned lit.
        f.HLine(76, 127, L + 2, Widgets.Grid);
        f.HLine(76 + lo / 127 * 51, 76 + hi / 127 * 51, L + 2, Lit(c, "Range Low", "Range High"));
        f.VLine(76 + lo / 127 * 51, L, L + 4, c.IsTurning("Range Low") ? Widgets.Hot : Widgets.Mid);
        f.VLine(76 + hi / 127 * 51, L, L + 4, c.IsTurning("Range High") ? Widgets.Hot : Widgets.Mid);
    }

    private static void NoteLength(DisplayContext c, LedFrame f)
    {
        // Four notes as they come out: soft to loud, low to high, with how much chance adds or takes.
        double[] ways = [c.P.N("Gate") * 0.5, Math.Log10(Math.Max(1, c.P.Raw("Ms", 250) / 10)) / 2.3, c.P.Raw("Percent", 100) / 200];
        int mode = Math.Clamp((int)Math.Round(c.P.Raw("Mode")), 0, 2);
        string[] names = ["Gate", "Ms", "Percent"];
        double random = c.P.N("Random"), byVelocity = c.P.Raw("Vel to Len"), byKey = c.P.Raw("Key to Len");
        int level = Lit(c, names[mode], "Vel to Len", "Key to Len", "Random");
        for (int i = 0; i < 4; i++)
        {
            double at = i / 1.5 - 1, length = Math.Clamp((0.04 + ways[mode]) * (1 + 0.8 * byVelocity * at) * (1 + 0.8 * byKey * at), 0.02, 1) * (GraphEnd - 12);
            double y = B - 5 - i * 10;
            f.VLine(0, y - 1, y + 3, Widgets.Dim);
            f.Rect(1, y, Math.Max(2, length), 3, level);
            if (random > 0.01) f.HLine(Math.Max(1, length * (1 - random * 0.7)), Math.Min(GraphEnd, length * (1 + random * 0.7)), y + 1, Widgets.Dim, dotted: true);
        }
        // The other two ways to set the length wait dimmed; the one in effect is named.
        for (int i = 0; i < 3; i++)
        {
            int y = L + i * 12;
            bool hot = c.IsTurning(names[i]);
            f.Text(((string[])["GATE", "TIME", "PERCENT"])[i], SideAt, y, hot ? Widgets.Hot : i == mode ? Widgets.Mark : Widgets.Dim);
            Bar(f, SideAt, y + 7, 34, 2, i switch { 0 => c.P.N("Gate"), 1 => ways[1], _ => c.P.N("Percent") }, hot ? Widgets.Hot : i == mode ? Widgets.Mark : Widgets.Dim, false);
        }
        f.VLine(SideAt - 3, L, B, Widgets.Grid);
    }

    private static void Velocity(DisplayContext c, LedFrame f)
    {
        // In against out, as MidiVelocity::transfer shapes it.
        const int size = 34;
        double low = c.P.N("Out Low"), high = c.P.N("Out High", 1), drive = Math.Max(0.05, c.P.Raw("Drive", 1)), level = c.P.N("Fixed");
        if (low > high) (low, high) = (high, low);
        int mode = Math.Clamp((int)Math.Round(c.P.Raw("Mode")), 0, 2);
        double Out(double v) => low + (high - low) * (mode switch
        {
            2 => level,
            1 => Math.Clamp(0.5 + Math.Sign(2 * v - 1) * Math.Pow(Math.Abs(2 * v - 1), 1 / drive) * 0.5, 0, 1),
            _ => Math.Pow(v, 1 / drive),
        });
        f.Box(0, L, size + 1, size + 1, Widgets.Grid);
        f.Line(0, B, size, L, Widgets.Grid, dotted: true);
        double random = c.P.N("Random");
        bool on = c.P.On("Random On");
        if ((on || c.IsTurning("Random")) && random > 0.01)
            for (int x = 1; x < size; x += 2) f.VLine(x, B - Math.Min(1, Out(x / (double)size) + random * 0.5) * size, B - Math.Max(0, Out(x / (double)size) - random * 0.5) * size, Lit(c, "Random") - 10);
        f.Curve(x => B - Out(x / (double)size) * size, 0, size, Lit(c, "Drive", "Fixed", "Out Low", "Out High"));
        Side(c, f, 42, 80, ("DRIVE", "Drive"), ("FIXED", "Fixed"), ("RANDOM", "Random"));
        Side(c, f, 88, ("OUT LOW", "Out Low"), ("OUT HIGH", "Out High"));
        f.Text(mode switch { 2 => "FIXED", 1 => "COMPAND", _ => "CURVE" }, 88, B - 5, Widgets.Mid);
        f.Text(on ? "" : "OFF", 69, L + 22, Widgets.Dim);
    }

    private static void Random(DisplayContext c, LedFrame f)
    {
        // How often a note is touched and how far it may land, thicker where it lands more often.
        const int mid = 26;
        double chance = c.P.N("Chance"), range = c.P.Num("Note Range"), octaves = c.P.N("Oct Amt"), time = c.P.N("Time Amt"), skip = c.P.N("Skip");
        int dist = (int)c.P.Num("Dist"), half = 2 + (int)Math.Round(time * 14);
        f.HLine(0, 42, mid, Widgets.Dim, dotted: true);
        double reach = range / 12 * 13;
        for (double y = -reach; y <= reach; y++)
        {
            double at = reach > 0 ? Math.Abs(y) / reach : 0, share = dist switch { 0 => Math.Exp(-3 * at * at), 1 => 1, _ => 1 - at };
            f.HLine(21 - half * (0.3 + 0.7 * share), 21 + half * (0.3 + 0.7 * share), mid - y, Math.Max(2, (int)Math.Round(share * (3 + 12 * chance))));
        }
        if (octaves > 0.01)
            foreach (int side in new[] { -1, 1 })
                f.HLine(21 - half * octaves, 21 + half * octaves, mid + side * 16, Lit(c, "Oct Amt"));
        f.Rect(19, mid - 1, 5, 3, Math.Max(1, (int)Math.Round(15 * (1 - skip))));
        Side(c, f, 48, 84, ("CHANCE", "Chance"), ("RANGE", "Note Range"), ("VELOCTY", "Vel Amt"), ("TIMING", "Time Amt"));
        f.VLine(89, L, B, Widgets.Grid);
        foreach (var (label, name, y) in new[] { ("OCTAVE", "Oct Amt", L), ("SKIP", "Skip", L + 9) })
        {
            f.Text(label, 92, y, c.IsTurning(name) ? Widgets.Hot : Widgets.Mid);
            Bar(f, 92, y + 6, 36, 2, c.P.N(name), c.IsTurning(name) ? Widgets.Hot : Widgets.Mark, false);
        }
        f.Text(LedFrame.Fit(c.P.Txt("Rate"), 36), 92, L + 20, c.IsTurning("Rate") ? Widgets.Hot : Widgets.Mark);
        f.Text(LedFrame.Fit(c.P.Txt("Dist"), 36), 92, L + 29, c.IsTurning("Dist") ? Widgets.Hot : Widgets.Mark);
    }

    private static void AddMidi(Dictionary<string, PageDisplay[]> d)
    {
        d["builtin:midi:arp"] = [Page("Main", Arp, c => c.P.Txt(c.P.On("Sync") ? "Rate" : "FreeRate"))];
        d["builtin:midi:chord"] = [Page("Main", Chord, c => "STRUM " + c.P.Txt("Strum"))];
        d["builtin:midi:scale"] = [Page("Main", Scale, c => NoteNames[ScaleInEffect(c).Root] + " " + c.P.Txt("Scale"))];
        d["builtin:midi:length"] = [Page("Main", NoteLength, c => c.P.Txt(((string[])["Gate", "Ms", "Percent"])[Math.Clamp((int)Math.Round(c.P.Raw("Mode")), 0, 2)]))];
        d["builtin:midi:velocity"] = [Page("Main", Velocity)];
        d["builtin:midi:random"] = [Page("Main", Random, c => "CHANCE " + PctShort(c.P.N("Chance")))];
        // A custom MIDI effect (specs/127): its parameters are whatever its script declares.
        d["builtin:midi:custom"] = [Page("Main", Bars)];
    }

    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    // MidiScale.cpp's presets (bit k = k semitones above the root); 10 = Custom (the Mask params).
    private static readonly int[] ScaleMasks = { 2741, 1453, 2477, 1709, 1451, 2773, 1717, 661, 1193, 4095 };

    /// <summary>The root and 12-bit mask Nota Scale runs: the selected preset (or the Custom mask)
    /// on the Root knob; while Follow Key or Learn moves them, what its telemetry reports
    /// ([2] root, [3] mask) — the telemetry only updates while audio runs.</summary>
    private static (int Root, int Mask) ScaleInEffect(DisplayContext c)
    {
        if (c.P.On("Follow Key") || c.P.On("Learn"))
        {
            int n = c.Scope(out var s, 64);
            if (n > 3 && s[3] > 0) return (((int)Math.Round(s[2]) % 12 + 12) % 12, (int)Math.Round(s[3]) & 4095);
        }
        int root = Math.Clamp((int)Math.Round(c.P.Raw("Root")), 0, 11);
        int scale = (int)Math.Round(c.P.Raw("Scale", 1));
        if (scale >= 0 && scale < ScaleMasks.Length) return (root, ScaleMasks[scale]);
        int mask = 0;
        for (int k = 0; k < 12; k++) if (c.P.On($"Mask {k}")) mask |= 1 << k;
        return (root, mask == 0 ? ScaleMasks[0] : mask);
    }
}
