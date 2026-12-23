// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Formula boxes (specs/127 T129, contracts/dsp-script.md § Formula boxes): a few lines of DSP
// script over the box's inlets (read only), outlets (assigned) and its state (`let` at the top
// of the text, kept from sample to sample: device state, or voice state in an instrument). The
// text is written into the lowered script line for line, its names made unique to the box, so
// an error in it still points at the formula's own line and column.

using Acornima;
using Acornima.Ast;
using Nota.Scripting.Dsp;

using Nota.Application.Patches;

namespace Nota.Scripting.Patches;

public static partial class DevicePatchCompiler
{
    private sealed partial class Lowering
    {
        private sealed record Edit(int Start, int End, string Text, int Line, int Column);

        private void EmitFormula(PatchBlock b, DeviceBlockDef def)
        {
            string text = b.Formula.Replace("\r", "");
            Script script;
            try
            {
                script = new Parser(new ParserOptions { Tolerant = false }).ParseScript(text);
            }
            catch (ParseErrorException e)
            {
                Errors.Add(new DspDiagnostic(e.LineNumber, e.Column + 1, e.Description) { Block = b.Id });
                return;
            }
            var nodes = Walk(script).ToList();
            var inletNames = def.Inputs.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var declared = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in nodes)
            {
                if (node is VariableDeclarator { Id: Identifier d })
                {
                    if (inletNames.Contains(d.Name) || def.Outputs.Any(p => p.Name == d.Name))
                        Errors.Add(Here(b, d, $"\"{d.Name}\" is an input or output of this box: give the value another name."));
                    else declared.Add(d.Name);
                }
                var target = node switch
                {
                    AssignmentExpression { Left: Identifier l } => l,
                    UpdateExpression { Argument: Identifier u } => u,
                    _ => null,
                };
                if (target is not null && inletNames.Contains(target.Name))
                    Errors.Add(Here(b, target, $"\"{target.Name}\" is an input: it is read only."));
            }
            if (Errors.Count > 0) return;

            // Names that are not references: a member's name after the dot, a property's key.
            var skip = new HashSet<Node>();
            foreach (var node in nodes)
            {
                if (node is MemberExpression { Computed: false } m) skip.Add(m.Property);
                if (node is Property { Computed: false, Shorthand: false } p) skip.Add(p.Key);
            }
            var state = script.Body.OfType<VariableDeclaration>().Where(v => v.Kind == VariableDeclarationKind.Let).ToList();
            var blank = state.Select(v => (v.Range.Start, v.Range.End)).ToList();

            // A formula fed audio runs once per channel, each with its own state.
            bool audio = def.Outputs.Count > 0 && def.Outputs[0].Kind == DevicePort.Audio;
            string?[] sides = audio ? ["l", "r"] : [null];
            var outs = def.Outputs.ToDictionary(p => p.Name, _ => new string[sides.Length], StringComparer.Ordinal);
            for (int c = 0; c < sides.Length; c++)
            {
                string? side = sides[c];
                string suffix = side is null ? "" : "_" + side;
                var rename = def.Inputs.ToDictionary(p => p.Name, p => Simple(Pick(Input(b, p), c)), StringComparer.Ordinal);
                foreach (var p in def.Outputs) rename[p.Name] = outs[p.Name][c] = Var(b, p.Name, side);
                foreach (var n in declared) rename[n] = _names[b.Id] + "_f_" + n + suffix;
                var edits = nodes.OfType<Identifier>()
                    .Where(id => !skip.Contains(id) && rename.ContainsKey(id.Name))
                    .Select(id => new Edit(id.Range.Start, id.Range.End, rename[id.Name], id.Location.Start.Line, id.Location.Start.Column))
                    .OrderBy(e => e.Start)
                    .ToList();

                // State: the top-level lets leave the text (blanked, so lines and columns stay)
                // for declarations that live as long as the device or the voice.
                foreach (var v in state)
                    foreach (var d in v.Declarations)
                        if (d.Id is Identifier id)
                            State(rename[id.Name], d.Init is null ? "0" : Apply(text, edits, d.Init.Range.Start, d.Init.Range.End),
                                b.Id, new DevicePatchLine(b.Id, d.Location.Start.Line, []));
                var kept = edits.Where(e => !blank.Any(r => e.Start >= r.Start && e.End <= r.End)).ToList();
                string body = Apply(Blank(text, blank), kept, 0, text.Length);

                foreach (var p in def.Outputs) Line($"let {outs[p.Name][c]} = 0;", b.Id);
                Line("{", b.Id);
                var lines = body.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    var on = kept.Where(e => e.Line == i + 1).Select(e => (e.Column, e.End - e.Start, e.Text.Length)).ToList();
                    _body.Add((lines[i], new DevicePatchLine(b.Id, i + 1, on)));
                }
                Line("}", b.Id);
            }
            foreach (var (name, values) in outs) _values[b.Id + "." + name] = values;
        }

        private static string Pick(string[] values, int channel) => values.Length == 2 ? values[channel] : values[0];

        private static DspDiagnostic Here(PatchBlock b, Node n, string message) =>
            new(n.Location.Start.Line, n.Location.Start.Column + 1, message) { Block = b.Id };

        // An inlet's value as an operand: names and numbers stand alone, a negative is bracketed.
        private static string Simple(string value) => value.StartsWith('-') ? "(" + value + ")" : value;

        private static string Apply(string text, List<Edit> edits, int start, int end)
        {
            var sb = new System.Text.StringBuilder();
            int at = start;
            foreach (var e in edits)
            {
                if (e.Start < start || e.End > end) continue;
                sb.Append(text, at, e.Start - at).Append(e.Text);
                at = e.End;
            }
            return sb.Append(text, at, end - at).ToString();
        }

        private static string Blank(string text, List<(int Start, int End)> ranges)
        {
            var chars = text.ToCharArray();
            foreach (var (s, e) in ranges)
                for (int i = s; i < e; i++)
                    if (chars[i] != '\n') chars[i] = ' ';
            return new string(chars);
        }

        private static IEnumerable<Node> Walk(Node root)
        {
            var stack = new Stack<Node>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                yield return n;
                foreach (var child in n.ChildNodes) if (child is not null) stack.Push(child);
            }
        }
    }
}
