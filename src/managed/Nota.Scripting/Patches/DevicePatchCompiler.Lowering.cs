// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The lowering itself: check the boxes and wires, order the boxes so every input is computed
// before it is read (a wire may loop back only through a one-sample delay), and write each box
// as a few lines of DSP script. An audio wire is two values (left, right), a control wire one;
// a library box with a signal input runs once per channel, so each channel keeps its own state.

using System.Text.Json.Nodes;
using Nota.Scripting.Dsp;

using Nota.Application.Patches;

namespace Nota.Scripting.Patches;

public static partial class DevicePatchCompiler
{
    private sealed partial class Lowering(PatchDocument doc, DeviceBlocks catalog)
    {
        public readonly List<DspDiagnostic> Errors = [];
        public readonly List<DevicePatchLine?> Map = [];
        private readonly List<string> _lines = [];
        private readonly List<(string Text, DevicePatchLine? At)> _top = [];      // state before the device
        private readonly List<(string Text, DevicePatchLine? At)> _voiceInit = []; // an instrument's per-voice state
        private readonly List<(string Text, DevicePatchLine? At)> _body = [];
        private readonly List<(string Text, DevicePatchLine? At)> _late = [];      // delay writes, after every box
        private readonly List<(string Text, DevicePatchLine? At)> _early = [];     // delay reads, before every box
        private readonly Dictionary<string, PatchBlock> _blocks = new(StringComparer.Ordinal);
        private readonly Dictionary<string, DeviceBlockDef> _defs = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PatchWire> _into = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string[]> _values = new(StringComparer.Ordinal);
        private string[] _out = ["0", "0"];

        private string Kind => doc.Kind;
        private bool Midi => Kind == "midiEffect";
        private bool Instrument => Kind == "instrument";

        public string Text() => string.Join("\n", _lines) + "\n";

        private void Fail(string message, string? block = null, PatchWire? wire = null) =>
            Errors.Add(new DspDiagnostic(0, 0, message) { Block = block, Wire = wire is null ? null : $"{wire.From} → {wire.To}" });

        private static DevicePatchLine At(string block) => new(block, 0, []);

        public void Run()
        {
            var blocks = doc.Blocks;
            var wires = doc.Wires;
            if (blocks.Count > PatchDocument.MaxBlocks) Fail($"A patch has at most {PatchDocument.MaxBlocks} boxes.");
            if (wires.Count > PatchDocument.MaxWires) Fail($"A patch has at most {PatchDocument.MaxWires} wires.");
            if (doc.Params.Count > DspCompiler.MaxParams) Fail($"A device has at most {DspCompiler.MaxParams} parameters.");
            if (Errors.Count > 0) return;
            if (blocks.FirstOrDefault(b => b.Type == "script") is { } script)
            {
                if (blocks.Count > 1) Fail("A script box stands alone: convert it to code, or remove the other boxes.", script.Id);
                else Script(script);
                return;
            }
            ReadBlocks(blocks);
            ReadParams();
            AudioFormulas(wires);
            ReadWires(wires);
            if (Errors.Count > 0) return;
            var order = Order(wires);
            if (order is null || Errors.Count > 0) return;
            foreach (var b in order) Emit(b);
            if (Errors.Count > 0) return;
            Assemble();
        }

        // A code-written device: its script is the whole program; errors keep their own lines.
        private void Script(PatchBlock b)
        {
            var lines = b.Source.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                _lines.Add(lines[i]);
                Map.Add(new DevicePatchLine(b.Id, i + 1, []));
            }
        }

        private void ReadBlocks(IReadOnlyList<PatchBlock> blocks)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var b in blocks)
            {
                if (!_blocks.TryAdd(b.Id, b)) { Fail($"Two boxes are called \"{b.Id}\".", b.Id); continue; }
                if (catalog.Find(b.Type) is null)
                {
                    Fail($"\"{b.Type}\" is not a box of {KindTitle()}.", b.Id);
                    continue;
                }
                _defs[b.Id] = PortsOf(doc, catalog, b);
                string stem = new string(b.Id.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                if (stem.Length == 0 || char.IsDigit(stem[0])) stem = "b" + stem;
                string name = stem;
                for (int i = 2; !used.Add(name); i++) name = stem + i;
                _names[b.Id] = name;
                if (b.Type == "formula") CheckFormulaPorts(b);
            }
            string end = Midi ? "midi.out" : "audio.out";
            var ends = blocks.Where(b => b.Type == end).ToList();
            if (ends.Count == 0) Fail(Midi ? "A MIDI effect patch needs a Notes out box." : Instrument ? "An instrument patch needs a Voice out box." : "An audio effect patch needs an Audio out box.");
            if (!Midi && ends.Count > 1) Fail("A patch has one out box.", ends[1].Id);
            foreach (var single in new[] { "audio.in", "midi.in", "voice.note" })
                if (blocks.Count(b => b.Type == single) > 1) Fail("A patch has one of this box.", blocks.Where(b => b.Type == single).ElementAt(1).Id);
        }

        private string KindTitle() => Kind switch { "midiEffect" => "a MIDI effect", "instrument" => "an instrument", _ => "an audio effect" };

        private void CheckFormulaPorts(PatchBlock b)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var n in b.Inputs.Concat(b.Outputs))
            {
                if (!IsIdentifier(n)) Fail($"\"{n}\" is not a name: use letters, digits and _.", b.Id);
                else if (!seen.Add(n)) Fail($"\"{n}\" is used twice.", b.Id);
            }
            if (b.Outputs.Count == 0) Fail("A formula has at least one output.", b.Id);
        }

        private void ReadParams()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in doc.Params)
            {
                if (!IsIdentifier(p.Id)) Fail($"The parameter \"{p.Id}\" needs a name of letters, digits and _.");
                else if (!seen.Add(p.Id)) Fail($"Two parameters are called \"{p.Id}\".");
            }
        }

        private void ReadWires(IReadOnlyList<PatchWire> wires)
        {
            foreach (var w in wires)
            {
                if (!_defs.TryGetValue(w.FromBlock, out var from) || !_defs.TryGetValue(w.ToBlock, out var to))
                {
                    Fail("This wire does not join two boxes.", wire: w);
                    continue;
                }
                var a = from.Output(w.FromPort);
                var b = to.Input(w.ToPort);
                if (a is null) Fail($"{w.FromBlock} has no output \"{w.FromPort}\".", wire: w);
                else if (b is null) Fail($"{w.ToBlock} has no input \"{w.ToPort}\".", wire: w);
                else if (!DeviceBlocks.Joins(a.Kind, b.Kind)) Fail($"A {Word(a.Kind)} output cannot go into a {Word(b.Kind)} input.", wire: w);
                else if (!_into.TryAdd(w.To, w)) Fail("This input already has a wire.", wire: w);
            }
        }

        // A formula with audio wired into it works on audio: its ports become audio ports (a
        // control value still goes in, on both channels), and so on down a chain of formulas.
        private void AudioFormulas(IReadOnlyList<PatchWire> wires)
        {
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var w in wires)
                {
                    if (!_blocks.TryGetValue(w.ToBlock, out var target) || target.Type != "formula"
                        || !_defs.TryGetValue(w.ToBlock, out var to) || to.Outputs.Count == 0 || to.Outputs[0].Kind == DevicePort.Audio
                        || !_defs.TryGetValue(w.FromBlock, out var from) || from.Output(w.FromPort)?.Kind != DevicePort.Audio)
                        continue;
                    _defs[w.ToBlock] = to with
                    {
                        Inputs = to.Inputs.Select(p => p with { Kind = DevicePort.Audio }).ToList(),
                        Outputs = to.Outputs.Select(p => p with { Kind = DevicePort.Audio }).ToList(),
                    };
                    changed = true;
                }
            }
        }

        private static string Word(DevicePort p) => p switch
        {
            DevicePort.Audio => "audio",
            DevicePort.Midi => "note",
            DevicePort.Trigger => "trigger",
            _ => "control",
        };

        // Kahn's order over the wires, in the document's order where it is free; a wire into a
        // one-sample delay does not order anything (the delay gives last sample's value).
        private List<PatchBlock>? Order(IReadOnlyList<PatchWire> wires)
        {
            var ids = _blocks.Keys.Where(_defs.ContainsKey).ToList();
            var needs = ids.ToDictionary(i => i, _ => 0, StringComparer.Ordinal);
            var next = ids.ToDictionary(i => i, _ => new List<string>(), StringComparer.Ordinal);
            foreach (var w in _into.Values)
            {
                if (_blocks[w.ToBlock].Type == "audio.delay") continue;
                needs[w.ToBlock]++;
                next[w.FromBlock].Add(w.ToBlock);
            }
            var order = new List<PatchBlock>();
            var ready = new Queue<string>(ids.Where(i => needs[i] == 0));
            while (ready.Count > 0)
            {
                string id = ready.Dequeue();
                order.Add(_blocks[id]);
                foreach (var n in next[id])
                    if (--needs[n] == 0) ready.Enqueue(n);
            }
            if (order.Count == ids.Count) return order;
            string stuck = ids.First(i => needs[i] > 0);
            Fail("This box is in a loop with no Delay 1 sample box: a wire may loop back only through one.", stuck);
            return null;
        }

        // ---- reading inputs -------------------------------------------------------------

        private string[] Input(PatchBlock b, DevicePortDef port)
        {
            int channels = port.Kind == DevicePort.Audio ? 2 : 1;
            if (_into.TryGetValue(b.Id + "." + port.Name, out var w) && _values.TryGetValue(w.From, out var v))
                return channels == 2 && v.Length == 1 ? [v[0], v[0]] : v;
            if (b.Params[port.Name] is JsonValue jv && jv.TryGetValue<double>(out var d) && double.IsFinite(d))
                return Enumerable.Repeat(Num(d), channels).ToArray();
            if (port.Default is { } def) return Enumerable.Repeat(Num(def), channels).ToArray();
            if (port.Kind == DevicePort.Audio) return ["0", "0"];
            if (port.Kind == DevicePort.Midi) { Fail("Notes out needs the note from Notes in.", b.Id); return ["n"]; }
            Fail($"\"{port.Name}\" needs a wire or a value.", b.Id);
            return ["0"];
        }

        private string Var(PatchBlock b, string port, string? channel = null) =>
            _names[b.Id] + "_" + port + (channel is null ? "" : "_" + channel);

        private void Line(string text, string block) => _body.Add((text, At(block)));

        // ---- the boxes ----------------------------------------------------------------

        private void Emit(PatchBlock b)
        {
            var def = _defs[b.Id];
            switch (b.Type)
            {
                case "audio.in":
                    _values[b.Id + ".out"] = ["l", "r"];
                    return;
                case "midi.in":
                    _values[b.Id + ".note"] = ["n"];
                    _values[b.Id + ".pitch"] = ["n.pitch"];
                    _values[b.Id + ".velocity"] = ["n.velocity"];
                    return;
                case "voice.note":
                    foreach (var p in def.Outputs) _values[b.Id + "." + p.Name] = ["note." + p.Name];
                    return;
                case "param.out":
                    foreach (var p in def.Outputs) _values[b.Id + "." + p.Name] = [p.Name];
                    return;
                case "value.number":
                    _values[b.Id + ".out"] = [Num(b.Params["value"] is JsonValue v && v.TryGetValue<double>(out var x) ? x : 0)];
                    return;
                case "audio.delay":
                    EmitDelay(b, def);
                    return;
                case "audio.gain":
                {
                    var input = Input(b, def.Inputs[0]);
                    string amount = Input(b, def.Inputs[1])[0];
                    string[] outs = [Var(b, "out", "l"), Var(b, "out", "r")];
                    for (int c = 0; c < 2; c++) Line($"const {outs[c]} = {input[c]} * {amount};", b.Id);
                    _values[b.Id + ".out"] = outs;
                    return;
                }
                case "audio.out":
                    _out = Input(b, def.Inputs[0]);
                    return;
                case "midi.out":
                    EmitSend(b, def);
                    return;
                case "formula":
                    EmitFormula(b, def);
                    return;
                default:
                    EmitCall(b, def);
                    return;
            }
        }

        private void EmitDelay(PatchBlock b, DeviceBlockDef def)
        {
            string[] state = [Var(b, "z", "l"), Var(b, "z", "r")];
            foreach (var s in state) State(s, "0", b.Id);
            // Its output is last sample's value, read before any box (or another delay) writes.
            string[] outs = [Var(b, "out", "l"), Var(b, "out", "r")];
            for (int c = 0; c < 2; c++) _early.Add(($"const {outs[c]} = {state[c]};", At(b.Id)));
            _values[b.Id + ".out"] = outs;
            // The write waits for every box: its input may come later in the order (a loop).
            _pendingDelays.Add((b, def));
        }

        private readonly List<(PatchBlock Block, DeviceBlockDef Def)> _pendingDelays = [];

        private void State(string name, string init, string block, DevicePatchLine? at = null)
        {
            if (Instrument) _voiceInit.Add(($"{name} = {init};", at ?? At(block)));
            else _top.Add(($"let {name} = {init};", at ?? At(block)));
        }

        private void EmitSend(PatchBlock b, DeviceBlockDef def)
        {
            string note = Input(b, def.Input("note")!)[0];
            var parts = new List<string> { "..." + note };
            foreach (var (port, field) in new[] { ("pitch", "pitch"), ("velocity", "velocity") })
                if (_into.ContainsKey(b.Id + "." + port) || b.Params[port] is JsonValue)
                    parts.Add($"{field}: {Input(b, def.Input(port)!)[0]}");
            if (_into.ContainsKey(b.Id + ".delay") || b.Params["delay"] is JsonValue)
                parts.Add($"at: {note}.at + {Input(b, def.Input("delay")!)[0]}");
            Line($"send({{ {string.Join(", ", parts)} }});", b.Id);
        }

        private void EmitCall(PatchBlock b, DeviceBlockDef def)
        {
            string fn = def.Intrinsic ?? b.Type;
            bool audio = def.Inputs.Count > 0 && def.Inputs[0].Kind == DevicePort.Audio;
            var args = def.Inputs.Select(p => Input(b, p)).ToList();
            int channels = audio ? 2 : 1;
            string[] side = audio ? ["l", "r"] : [];
            var outs = def.Outputs.Select(_ => new string[channels]).ToList();
            for (int c = 0; c < channels; c++)
            {
                string call = $"{fn}({string.Join(", ", args.Select(a => a.Length == 2 ? a[c] : a[0]))})";
                var names = def.Outputs.Select(p => Var(b, p.Name, audio ? side[c] : null)).ToList();
                for (int o = 0; o < names.Count; o++) outs[o][c] = names[o];
                Line(names.Count == 1 ? $"const {names[0]} = {call};" : $"const [{string.Join(", ", names)}] = {call};", b.Id);
            }
            for (int o = 0; o < def.Outputs.Count; o++) _values[b.Id + "." + def.Outputs[o].Name] = outs[o];
        }

        // ---- the script -----------------------------------------------------------------

        private void Add(string text, DevicePatchLine? at = null)
        {
            foreach (var line in text.Split('\n'))
            {
                _lines.Add(line);
                Map.Add(at);
            }
        }

        private void Assemble()
        {
            foreach (var (b, def) in _pendingDelays)
            {
                var input = Input(b, def.Inputs[0]);
                for (int c = 0; c < 2; c++) _late.Add(($"{Var(b, "z", c == 0 ? "l" : "r")} = {input[c]};", At(b.Id)));
            }
            Add("// Lowered from a patch: every line names its box in the patch.");
            foreach (var (text, at) in _top) Add(text, at);
            Add("export default device({");
            Add($"  kind: {Quote(DeviceBlocks.ScriptKinds[Kind])},");
            Add($"  name: {Quote(doc.Name.Length > 0 ? doc.Name : "Custom")},");
            if (doc.Params.Count > 0)
            {
                Add("  params: {");
                foreach (var p in doc.Params) Add($"    {p.Id}: {ParamCall(p)},");
                Add("  },");
            }
            // The card goes with it, so Convert to code keeps the layout (JSON is a JS literal).
            if (doc.Card is { } card) Add($"  card: {card.ToJsonString()},");
            if (Instrument)
            {
                Add($"  voices: {Voices()},");
                Add("  voice: {");
                if (_voiceInit.Count > 0)
                {
                    Add("    noteOn() {");
                    foreach (var (text, at) in _voiceInit) Add("      " + text, at);
                    Add("    },");
                }
                Add("    process() {");
                Body("      ");
                Add($"      return [{_out[0]}, {_out[1]}];");
                Add("    },");
                Add("  },");
            }
            else if (Midi)
            {
                Add("  onNote(n) {");
                Body("    ");
                Add("  },");
            }
            else
            {
                Add("  process(l, r) {");
                Body("    ");
                Add($"    return [{_out[0]}, {_out[1]}];");
                Add("  },");
            }
            Add("});");
        }

        private void Body(string indent)
        {
            foreach (var (text, at) in _early) Add(indent + text, at);
            foreach (var (text, at) in _body) Add(at is { SourceLine: > 0 } ? text : indent + text, at);
            foreach (var (text, at) in _late) Add(indent + text, at);
        }

        private int Voices() => Math.Clamp(doc.Voices ?? 8, 1, DspCompiler.MaxVoices);

        private static string ParamCall(PatchParam p)
        {
            if (p.Choices.Count > 0)
                return $"choice([{string.Join(", ", p.Choices.Select(Quote))}], {Num(Math.Round(p.Default))})";
            string range = $"{Num(p.Default)}, {Num(p.Min)}, {Num(p.Max)}";
            return p.Unit switch
            {
                "%" when p.Min == 0 && p.Max == 1 => $"percent({Num(p.Default * 100)})",
                "Hz" => $"hz({range})",
                "dB" => $"db({range})",
                "ms" => $"ms({range})",
                "toggle" => $"toggle({(p.Default >= 0.5 ? "true" : "false")})",
                "int" => $"int({range})",
                _ => p.Unit.Length > 0 ? $"number({range}, {Quote(p.Unit)})" : $"number({range})",
            };
        }
    }
}
