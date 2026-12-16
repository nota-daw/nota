// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Device patches (specs/127 step 7, T124/T125): a tremolo drawn as a patch with a formula box
// plays what the same tremolo written as code plays; a code-written device opens as one script
// box; Convert to code gives the same program; and the checks a patch needs name the box or the
// wire, a formula's own errors its line and column.

using System.Text.Json.Nodes;
using Nota.Scripting.Devices;
using Nota.Scripting.Dsp;
using Nota.Application.Patches;
using Nota.Scripting.Patches;
using Nota.Scripting.Trust;

namespace Nota.SmokeTest;

internal static class DevicePatchTests
{
    private const string TremoloScript = """
        let phase = 0;
        export default device({
          kind: "audio",
          name: "Tremolo",
          params: { rate: hz(4, 0.1, 20), depth: percent(60) },
          process(l, r) {
            phase = wrap(phase + rate / sr, 1);
            const g = 1 - depth * (0.5 + 0.5 * sin(tau * phase));
            return [l * g, r * g];
          },
        });
        """;

    private const string TremoloFormula = "let phase = 0\nphase = wrap(phase + rate / sr, 1)\nout = 1 - depth * (0.5 + 0.5 * sin(tau * phase))";

    internal static PatchDocument TremoloPatch(string formula = TremoloFormula)
    {
        var doc = new PatchDocument("audioEffect", "Tremolo");
        doc.SetParams([
            new PatchParam("rate", "Rate", 0.1, 20, 4, "Hz", "log", []),
            new PatchParam("depth", "Depth", 0, 1, 0.6, "%", "linear", []),
        ]);
        doc.AddBlock("audio.in", 20, 40, id: "in");
        doc.AddBlock("param.out", 20, 140, id: "p");
        doc.AddBlock("formula", 200, 140, id: "lfo");
        doc.SetFormula("lfo", ["rate", "depth"], ["out"], formula);
        doc.AddBlock("audio.gain", 380, 40, id: "g");
        doc.AddBlock("audio.out", 540, 40, id: "out");
        foreach (var (a, b) in new[] { ("in.out", "g.in"), ("p.rate", "lfo.rate"), ("p.depth", "lfo.depth"), ("lfo.out", "g.amount"), ("g.out", "out.in") })
            doc.AddWire(PatchWire.Parse(a, b)!);
        return doc;
    }

    public static IEnumerable<(bool, string)> RunPatchParity(string dir)
    {
        var (e1, t1, d1) = CustomDeviceTests.Make(dir);
        using var _1 = e1;
        var (e2, t2, d2) = CustomDeviceTests.Make(dir);
        using var _2 = e2;
        var s1 = new CustomDeviceService(e1.CustomDevices, e1.Tracks, new TrustStore(Path.Combine(dir, "trust-patch-1")));
        var s2 = new CustomDeviceService(e2.CustomDevices, e2.Tracks, new TrustStore(Path.Combine(dir, "trust-patch-2")));
        var patch = TremoloPatch();
        var lowered = DevicePatchCompiler.Lower(patch, s1.Library);
        yield return (lowered.Ok, "the tremolo patch lowers to a script " + string.Join("; ", lowered.Errors));

        var fromCode = s1.Apply(t1, d1, TremoloScript, checkpoint: false);
        var fromPatch = s2.Apply(t2, d2, patch.ToJson(), checkpoint: false);
        yield return (fromCode.Ok && fromPatch.Ok, "the script and the patch both apply " + string.Join("; ", fromCode.Errors.Concat(fromPatch.Errors)));
        var code = CustomDeviceTests.Render(e1);
        var drawn = CustomDeviceTests.Render(e2);
        double worst = 0;
        for (int i = 0; i < code.Length; i++) worst = Math.Max(worst, Math.Abs(code[i] - drawn[i]));
        yield return (worst < 1e-6 && CustomDeviceTests.Rms(code, 4800, 38400) > 0.05,
            $"the patch plays what the script plays within −120 dBFS (worst {20 * Math.Log10(Math.Max(worst, 1e-12)):F0} dBFS)");

        // Code and Patch stay in step: a code-written device is one script box, the same program.
        var direct = DspCompiler.Compile(TremoloScript, s1.Library);
        var boxed = DevicePatchCompiler.FromScript(TremoloScript, 0, "Tremolo");
        var viaBox = DspCompiler.Compile(boxed.ToJson(), s1.Library);
        yield return (boxed.Blocks is [{ Type: "script" }] && viaBox.Ok && viaBox.Bytes.SequenceEqual(direct.Bytes),
            "a code-written device opens in Patch as one script box that compiles to the same program");
        yield return (DevicePatchCompiler.ScriptOf(boxed) == TremoloScript, "the script box gives its code back unchanged");

        // Convert to code: the lowered text is the source, and it is the same program.
        var viaPatch = DspCompiler.Compile(patch.ToJson(), s1.Library);
        var viaText = DspCompiler.Compile(lowered.Script, s1.Library);
        yield return (viaPatch.Ok && viaText.Ok && viaPatch.Bytes.SequenceEqual(viaText.Bytes),
            "Convert to code gives a script that compiles to the patch's own program");
        yield return (DspCompiler.KindOf(patch.ToJson()) == 0 && DspCompiler.KindOf(new PatchDocument("midiEffect").ToJson()) == 1,
            "a patch's kind is read from the document");

        // A loop through a one-sample delay compiles; the same loop without it does not.
        var loop = new PatchDocument("audioEffect", "Feedback");
        loop.AddBlock("audio.in", 0, 0, id: "in");
        loop.AddBlock("audio.gain", 0, 0, new JsonObject { ["amount"] = 0.5 }, id: "fb");
        loop.AddBlock("audio.delay", 0, 0, id: "z");
        loop.AddBlock("audio.out", 0, 0, id: "out");
        loop.AddBlock("formula", 0, 0, id: "sum");
        loop.SetFormula("sum", ["a", "b"], ["out"], "out = a + b");
        foreach (var (a, b) in new[] { ("in.out", "sum.a"), ("fb.out", "sum.b"), ("sum.out", "z.in"), ("z.out", "fb.in"), ("sum.out", "out.in") })
            loop.AddWire(PatchWire.Parse(a, b)!);
        var looped = DspCompiler.Compile(loop.ToJson(), s1.Library);
        yield return (looped.Ok, "a wire may loop back through Delay 1 sample " + string.Join("; ", looped.Errors));

        // MIDI and instrument patches lower and compile too.
        var midi = new PatchDocument("midiEffect", "Fifth");
        midi.AddBlock("midi.in", 0, 0, id: "in");
        midi.AddBlock("formula", 0, 0, id: "up");
        midi.SetFormula("up", ["p"], ["out"], "out = p + 7");
        midi.AddBlock("midi.out", 0, 0, id: "out");
        foreach (var (a, b) in new[] { ("in.note", "out.note"), ("in.pitch", "up.p"), ("up.out", "out.pitch") })
            midi.AddWire(PatchWire.Parse(a, b)!);
        var midiResult = DspCompiler.Compile(midi.ToJson(), s1.MidiLibrary);
        yield return (midiResult.Ok && midiResult.Program!.Kind == 1, "a MIDI effect patch compiles " + string.Join("; ", midiResult.Errors));

        var synth = new PatchDocument("instrument", "Saw");
        synth.AddBlock("voice.note", 0, 0, id: "note");
        synth.AddBlock("audio.saw", 0, 0, id: "osc");
        synth.AddBlock("voice.adsr", 0, 0, new JsonObject { ["attack"] = 5, ["decay"] = 100, ["sustain"] = 0.7, ["release"] = 200 }, id: "env");
        synth.AddBlock("audio.gain", 0, 0, id: "vca");
        synth.AddBlock("audio.out", 0, 0, id: "out");
        foreach (var (a, b) in new[] { ("note.hz", "osc.hz"), ("note.gate", "env.gate"), ("osc.out", "vca.in"), ("env.out", "vca.amount"), ("vca.out", "out.in") })
            synth.AddWire(PatchWire.Parse(a, b)!);
        var synthResult = DspCompiler.Compile(synth.ToJson(), s1.InstrumentLibrary);
        yield return (synthResult.Ok && synthResult.Program!.Kind == 2, "an instrument patch compiles " + string.Join("; ", synthResult.Errors));
    }

    // Card layout (T131): a script's card: { … } and a patch's card read the same; the layout
    // editor keeps what it does not edit.
    public static IEnumerable<(bool, string)> RunCardLayout()
    {
        const string script = """
            export default device({
              params: { rate: hz(0.1, 20, 4), depth: percent(60) },
              card: { sections: [
                { title: "Scope", w: 470, controls: [{ type: "scope", tap: "g.out" }] },
                { title: "Modulation", controls: [{ type: "knob", param: "rate", size: 44 }, { type: "knob", param: "depth" }] },
              ] },
              process(l, r) { return [l, r] },
            })
            """;
        yield return (CustomCardLayout.Read(script) is [{ Title: "Scope", Params: [] }, { Title: "Modulation", Params: ["rate", "depth"] }],
            "card layout: a script's card sections and their knobs");
        yield return (CustomCardLayout.Read("export default device({ process(l, r) { return [l, r] } })") is null,
            "card layout: a script with no card has none");
        var doc = TremoloPatch();
        doc.Card = (JsonObject?)JsonNode.Parse("""
            { "theme": "x", "sections": [ { "title": "Scope", "w": 470, "controls": [ { "type": "scope", "tap": "g.out" }, { "type": "knob", "param": "rate", "size": 44 } ] } ] }
            """);
        var edited = CardSections.Card([new("Main", ["depth", "rate"]), new("More", [])], doc.Card);
        string json = edited.ToJsonString();
        yield return (json.Contains("\"theme\":\"x\"") && json.Contains("\"w\":470") && json.Contains("\"scope\"") && json.Contains("\"size\":44"),
            $"card layout: the editor keeps sizes, other controls and a knob's own keys ({json})");
        doc.Card = edited;
        yield return (CustomCardLayout.Read(doc.ToJson()) is [{ Title: "Main", Params: ["depth", "rate"] }, { Title: "More", Params: [] }],
            "card layout: a patch's card reads back as written");

        // A card drawn in the Card view (T131): placed controls, read back where they were put;
        // a card of sections lays its parameters out in columns, one control each.
        (string, string, int)[] ps = [("rate", "number", 0), ("depth", "number", 0), ("on", "toggle", 0), ("shape", "choice", 3), ("mode", "choice", 6)];
        var arranged = FreeCard.Read(doc.Card, ps);
        yield return (arranged.Count(c => c.Param is not null) == 5 && arranged.Count(c => c.Type == CardControlTypes.Section) == 3
                && arranged.First(c => c.Param == "on").Type == CardControlTypes.Switch
                && arranged.First(c => c.Param == "shape").Type == CardControlTypes.Segments
                && arranged.First(c => c.Param == "mode").Type == CardControlTypes.Menu
                && arranged.All(c => c.X >= 0 && c.Y >= 0 && c.X + c.Extent.W <= FreeCard.Width && c.Y + c.Extent.H <= FreeCard.Height),
            $"free card: sections are laid out in columns of controls that suit each parameter, inside the card ({arranged.Count})");
        CardControl[] placed =
        [
            new(CardControlTypes.Section, 8, 8, 240, 220, Text: "Main"),
            new(CardControlTypes.Knob, 24, 40, Param: "rate", Size: 24, ShowValue: false),
            new(CardControlTypes.Scope, 272, 16, 200, 96, Tap: 2),
            new(CardControlTypes.Label, 272, 120, 120, 16, Text: "Hello"),
        ];
        var free = FreeCard.Card(placed, doc.Card);
        doc.Card = free;
        var back = FreeCard.Read(PatchDocument.Parse(doc.ToJson()).Doc!.Card, ps);
        yield return (back.SequenceEqual(placed) && !free.ContainsKey("sections") && (string?)free["theme"] == "x",
            "free card: placed controls read back as written; sections give way, the card's other keys stay");
        yield return (FreeCard.IsFree(free) && !FreeCard.IsFree(edited) && FreeCard.Snap(13) == 16 && FreeCard.Snap(11) == 8,
            "free card: a card with placed controls is free; places snap to the 8 px grid");
    }

    public static IEnumerable<(bool, string)> RunPatchErrors(string dir)
    {
        var (e, _, _) = CustomDeviceTests.Make(dir);
        using var _e = e;
        var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-patch-errors")));
        var lib = svc.Library;
        IReadOnlyList<DspDiagnostic> Errors(PatchDocument doc) => DspCompiler.Compile(doc.ToJson(), lib).Errors;

        var unknown = TremoloPatch();
        unknown.AddBlock("audio.nope", 0, 0, id: "x");
        var u = Errors(unknown);
        yield return (u.Any(d => d.Block == "x" && d.Message.Contains("audio.nope")), "an unknown box is named: " + string.Join("; ", u));

        var mismatch = TremoloPatch();
        mismatch.RemoveWire(PatchWire.Parse("lfo.out", "g.amount")!);
        mismatch.AddWire(PatchWire.Parse("in.out", "g.amount")!);
        var m = Errors(mismatch);
        yield return (m.Any(d => d.Wire == "in.out → g.amount" && d.Message.Contains("audio")), "a type mismatch names the wire: " + string.Join("; ", m));

        var twice = TremoloPatch();
        twice.AddWire(PatchWire.Parse("in.out", "out.in")!);
        var w = Errors(twice);
        yield return (w.Any(d => d.Wire == "in.out → out.in" && d.Message.Contains("already has a wire")), "an input with two wires names the wire: " + string.Join("; ", w));

        var cycle = new PatchDocument("audioEffect", "Loop");
        cycle.AddBlock("audio.in", 0, 0, id: "in");
        cycle.AddBlock("audio.gain", 0, 0, id: "a");
        cycle.AddBlock("audio.gain", 0, 0, id: "b");
        cycle.AddBlock("audio.out", 0, 0, id: "out");
        foreach (var (x, y) in new[] { ("a.out", "b.in"), ("b.out", "a.in"), ("b.out", "out.in") })
            cycle.AddWire(PatchWire.Parse(x, y)!);
        var c = Errors(cycle);
        yield return (c.Any(d => d.Block is "a" or "b" && d.Message.Contains("Delay 1 sample")), "a loop without a delay names a box in it: " + string.Join("; ", c));

        var big = new PatchDocument("audioEffect", "Big");
        for (int i = 0; i <= PatchDocument.MaxBlocks; i++) big.AddBlock("value.number", 0, 0);
        var b = Errors(big);
        yield return (b.Any(d => d.Message.Contains("at most 512")), "over the box limit is refused: " + string.Join("; ", b));

        var missing = new PatchDocument("audioEffect", "Nothing");
        missing.AddBlock("audio.in", 0, 0, id: "in");
        var mo = Errors(missing);
        yield return (mo.Any(d => d.Message.Contains("Audio out")), "a patch with no out box is refused: " + string.Join("; ", mo));

        var typo = Errors(TremoloPatch("let phase = 0\nout = 1 +* 2"));
        yield return (typo.Any(d => d.Block == "lfo" && d.Line == 2), "a formula's syntax error gives its own line: " + string.Join("; ", typo));

        // The error is past a renamed name ("out" becomes longer in the lowered text): the
        // column still counts the formula's own characters.
        var name = Errors(TremoloPatch("let phase = 0\nout = sinn(depth)"));
        yield return (name.Any(d => d.Block == "lfo" && d.Line == 2 && d.Column == 7 && d.Message.Contains("sinn")),
            "a formula's unknown name gives its line and column: " + string.Join("; ", name));

        var write = Errors(TremoloPatch("rate = 2\nout = rate"));
        yield return (write.Any(d => d.Block == "lfo" && d.Line == 1 && d.Message.Contains("read only")), "a formula cannot write its input: " + string.Join("; ", write));

        var alone = DevicePatchCompiler.FromScript("export default device({ kind: \"audio\", process(l, r) { return [l, r]; } });", 0, "x");
        alone.AddBlock("audio.out", 0, 0);
        var al = Errors(alone);
        yield return (al.Any(d => d.Message.Contains("stands alone")), "a script box stands alone: " + string.Join("; ", al));

        // The assistant's side: the box catalogue, and check_dsp / draft_custom_device with a patch.
        Nota.Mcp.ICustomDeviceAuthoring ai = svc;
        var boxes = ai.PatchBlocks("audioEffect");
        yield return (boxes.Any(x => x.Type == "audio.lowpass" && x.Inputs.Contains("x: audio") && x.Inputs.Contains("q: control = 0.7071"))
            && boxes.Any(x => x.Type == "formula") && !boxes.Any(x => x.Type.StartsWith("voice.", StringComparison.Ordinal))
            && ai.PatchBlocks("instrument").Any(x => x.Type == "voice.adsr") && ai.PatchBlocks("midiEffect").Any(x => x.Type == "midi.quantize"),
            "list_patch_blocks gives each kind its boxes, ports and defaults");
        yield return (ai.Check(TremoloPatch().ToJson()).Count == 0 && ai.Check(unknown.ToJson()) is [var named] && named.StartsWith("x: ", StringComparison.Ordinal),
            "check_dsp takes a patch and names the box");
        var (e3, t3, d3) = CustomDeviceTests.Make(dir);
        using (e3)
        {
            var s3 = new CustomDeviceService(e3.CustomDevices, e3.Tracks, new TrustStore(Path.Combine(dir, "trust-patch-draft")));
            ((Nota.Mcp.ICustomDeviceAuthoring)s3).Draft(t3, d3, TremoloPatch().ToJson(), "assistant", "tremolo patch");
            yield return (s3.DraftOf(t3, d3)?.Source is { } src && PatchDocument.Looks(src), "draft_custom_device leaves a patch as the draft");
        }

        var scriptError = DevicePatchCompiler.FromScript("export default device({\n  kind: \"audio\",\n  process(l, r) { return [l, rr]; },\n});", 0, "x");
        var se = Errors(scriptError);
        yield return (se.Any(d => d.Block == "script1" && d.Line == 3), "a script box's error keeps the script's line: " + string.Join("; ", se));
    }
}
