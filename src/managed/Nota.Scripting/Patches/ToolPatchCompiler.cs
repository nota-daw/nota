// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Tool patch → script (specs/127 T071, FR-018, FR-020, research R12). A tool patch is lowered to
// JavaScript that the scripts runtime runs as it is: the same limits, undo, trust and
// publishing as a script. That text is also what Show as script prints, so the two can be
// compared. Each emitted line remembers its box, so an error at a line lights the box (US5-3).
//
// Lowering: an `On run` box becomes the tool's run(args); every other event box becomes an
// on(event, handler, { onStop, ...filter }). From an event, event wires are followed in order: a
// box that is started emits its statement, then its own event outputs are followed. A value
// input is an expression: a literal set on the box, an event's payload field, an operation's
// result (only after that operation ran on the same path), a loop's item, or a pure box
// (math, compare, list…) inlined.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Nota.Mcp;

using Nota.Application.Patches;

namespace Nota.Scripting.Patches;

public static partial class ToolPatchCompiler
{
    /// <summary>Check a wire before it is made (the editor's live check, FR-017).</summary>
    public static string? CheckWire(PatchDocument doc, ToolBlocks blocks, PatchWire w)
    {
        if (w.FromBlock == w.ToBlock) return "A box cannot be wired to itself";
        if (doc.Block(w.FromBlock) is not { } fb || blocks.Find(fb.Type) is not { } fd) return $"There is no box {w.FromBlock}";
        if (doc.Block(w.ToBlock) is not { } tb || blocks.Find(tb.Type) is not { } td) return $"There is no box {w.ToBlock}";
        if (fd.Output(w.FromPort) is not { } from) return $"{fd.Title} has no output {w.FromPort}";
        if (td.Input(w.ToPort) is not { } to) return $"{td.Title} has no input {w.ToPort}";
        if (ToolBlocks.Refuse(from, to) is { } why) return why;
        if (to.Kind == PortKind.Value && doc.Wires.Any(x => x.To == w.To && x != w)) return $"{to.Label} already has a wire: one value per input";
        if (doc.Wires.Contains(w)) return "They are already wired";
        return null;
    }

    public static CompiledPatch Compile(PatchDocument doc, ToolBlocks blocks)
    {
        var c = new Compilation(doc, blocks);
        c.Run();
        return new CompiledPatch(c.Text(), c.Errors, c.LineBlocks);
    }

    [GeneratedRegex(@"[^A-Za-z0-9_]")]
    private static partial Regex NotIdent();

    internal static string Ident(string id) => NotIdent().Replace(id, "_");

    private sealed class Compilation(PatchDocument doc, ToolBlocks catalog)
    {
        public readonly List<PatchError> Errors = [];
        public readonly List<string?> LineBlocks = [];
        private readonly List<string> _lines = [];
        private readonly Dictionary<string, (PatchBlock Block, BlockDef Def)> _boxes = new();
        private readonly List<PatchWire> _wires = [];

        public string Text() => string.Join("\n", _lines) + "\n";

        private void Line(string text, string? block, int indent)
        {
            _lines.Add(new string(' ', indent * 2) + text);
            LineBlocks.Add(block);
        }

        // What a path has in scope: the event (its payload is `ev`), operations that ran, loops.
        private sealed record Scope(string? Event, bool IsRun, HashSet<string> Ran, Dictionary<string, string> Loops, List<string> Path)
        {
            public Scope Branch() => this with { Ran = [.. Ran], Loops = new(Loops), Path = [.. Path] };
        }

        public void Run()
        {
            var blocks = doc.Blocks;
            if (blocks.Count > PatchDocument.MaxBlocks) Errors.Add(new($"A patch has at most {PatchDocument.MaxBlocks} boxes"));
            if (doc.Wires.Count > PatchDocument.MaxWires) Errors.Add(new($"A patch has at most {PatchDocument.MaxWires} wires"));
            if (doc.Kind != "tool") Errors.Add(new($"A {doc.Kind} patch is a device: it is not run as a tool"));
            foreach (var b in blocks)
            {
                if (_boxes.ContainsKey(b.Id)) { Errors.Add(new("Two boxes have this id", b.Id)); continue; }
                if (catalog.Find(b.Type) is not { } def) { Errors.Add(new($"Unknown box \"{b.Type}\"", b.Id)); continue; }
                _boxes[b.Id] = (b, def);
            }
            foreach (var w in doc.Wires)
            {
                if (!_boxes.TryGetValue(w.FromBlock, out var f) || !_boxes.TryGetValue(w.ToBlock, out var t))
                {
                    Errors.Add(new("The wire's box is gone", Wire: w));
                    continue;
                }
                var from = f.Def.Output(w.FromPort);
                var to = t.Def.Input(w.ToPort);
                if (from is null || to is null) { Errors.Add(new($"No port {(from is null ? w.FromPort : w.ToPort)}", Wire: w)); continue; }
                if (ToolBlocks.Refuse(from, to) is { } why) { Errors.Add(new(why, Wire: w)); continue; }
                if (to.Kind == PortKind.Value && _wires.Any(x => x.To == w.To)) { Errors.Add(new($"{to.Label} has two wires: one value per input", w.ToBlock, w)); continue; }
                _wires.Add(w);
            }
            if (Errors.Count > 0) return;

            var events = _boxes.Values.Where(b => b.Def.Family == BlockFamily.Event).ToList();
            if (events.Count == 0) { Errors.Add(new("Add an event box (On run, On bar start…): nothing starts this patch")); return; }

            Line($"// {Escape(doc.Name)} — a tool patch, shown as script (read-only).", null, 0);
            var run = events.Where(e => e.Def.Type == "event.run").ToList();
            if (run.Count > 1) Errors.Add(new("A patch has one On run box", run[1].Block.Id));
            if (run.Count > 0) EmitTool(run[0].Block);
            foreach (var (b, def) in events.Where(e => e.Def.Type != "event.run"))
                EmitListener(b, def);
        }

        private void EmitTool(PatchBlock runBox)
        {
            var scope = new Scope(runBox.Id, true, [], new(), [runBox.Id]);
            var safety = Reachable(runBox.Id).Select(id => _boxes[id].Def.Safety).DefaultIfEmpty(Safety.Read).Max();
            var ps = _boxes.Values.Where(b => b.Def.Type == "value.param").ToList();
            Line("export default tool({", runBox.Id, 0);
            Line($"name: {Str(doc.Name.Length > 0 ? doc.Name : "Patch tool")},", runBox.Id, 1);
            if (doc.Description.Length > 0) Line($"description: {Str(doc.Description)},", runBox.Id, 1);
            Line($"can: {Str(safety switch { Safety.Read => "read", Safety.Change => "change", _ => "destroy" })},", runBox.Id, 1);
            if (ps.Count > 0)
            {
                Line("params: {", runBox.Id, 1);
                foreach (var (b, _) in ps) Line($"{ParamName(b)}: {ParamHelper(b)},", b.Id, 2);
                Line("},", runBox.Id, 1);
            }
            Line("run(args) {", runBox.Id, 1);
            Follow(runBox.Id, "fired", scope, 2);
            Line("},", runBox.Id, 1);
            Line("});", runBox.Id, 0);
        }

        private void EmitListener(PatchBlock box, BlockDef def)
        {
            var opts = new JsonObject();
            string stop = (string?)box.Params["onStop"] ?? "restore";
            opts["onStop"] = stop == "keep" ? "keep" : "restore";
            foreach (var f in def.Inputs.Where(p => p.InlineOnly && p.Name != "onStop"))
                if (box.Params[f.Name] is JsonNode v && v.ToJsonString() is not ("\"\"" or "null")) opts[f.Name] = v.DeepClone();
            Line($"on({Str(def.Event!)}, function (ev) {{", box.Id, 0);
            Follow(box.Id, "fired", new Scope(box.Id, false, [], new(), [box.Id]), 1);
            Line($"}}, {opts.ToJsonString()});", box.Id, 0);
        }

        // Every box an event path from this one can start (for the tool's `can`).
        private HashSet<string> Reachable(string start)
        {
            var seen = new HashSet<string>();
            var todo = new Stack<string>([start]);
            while (todo.Count > 0)
            {
                var from = todo.Pop();
                foreach (var w in _wires.Where(w => w.FromBlock == from && IsEventWire(w)))
                    if (seen.Add(w.ToBlock)) todo.Push(w.ToBlock);
            }
            return seen;
        }

        private bool IsEventWire(PatchWire w) => _boxes[w.FromBlock].Def.Output(w.FromPort)?.Kind == PortKind.Event;

        private void Follow(string block, string port, Scope scope, int indent)
        {
            foreach (var w in _wires.Where(w => w.FromBlock == block && w.FromPort == port))
                Start(w.ToBlock, scope, indent);
        }

        private void Start(string id, Scope scope, int indent)
        {
            var (b, def) = _boxes[id];
            if (scope.Path.Contains(id)) { Errors.Add(new("Events go round in a loop through this box", id)); return; }
            scope.Path.Add(id);
            try
            {
                switch (def.Type)
                {
                    case "logic.if":
                    {
                        string value = Expr(id, "value", scope), than = Expr(id, "than", scope);
                        string op = (string?)b.Params["op"] ?? "is yes";
                        string test = op switch
                        {
                            "=" => $"__eq({value}, {than})",
                            "≠" => $"!__eq({value}, {than})",
                            "<" or "≤" or ">" or "≥" => $"{value} {Js(op)} {than}",
                            _ => $"!!({value})",
                        };
                        Line($"if ({test}) {{", id, indent);
                        Follow(id, "yes", scope.Branch(), indent + 1);
                        if (_wires.Any(w => w.FromBlock == id && w.FromPort == "no"))
                        {
                            Line("} else {", id, indent);
                            Follow(id, "no", scope.Branch(), indent + 1);
                        }
                        Line("}", id, indent);
                        break;
                    }
                    case "logic.forEach":
                    case "logic.repeat":
                    {
                        string v = Ident(id);
                        bool each = def.Type == "logic.forEach";
                        string source = each ? Expr(id, "list", scope) : $"Math.max(0, Math.floor({Expr(id, "times", scope)}))";
                        Line(each ? $"var list_{v} = {source} || [];" : $"var n_{v} = {source};", id, indent);
                        Line(each ? $"for (var i_{v} = 0; i_{v} < list_{v}.length; i_{v}++) {{" : $"for (var i_{v} = 0; i_{v} < n_{v}; i_{v}++) {{", id, indent);
                        var inner = scope.Branch();
                        inner.Loops[id] = v;
                        Follow(id, "each", inner, indent + 1);
                        Line("}", id, indent);
                        Follow(id, "done", scope, indent);
                        break;
                    }
                    case "logic.print":
                        Line($"log({Expr(id, "value", scope)});", id, indent);
                        Follow(id, "done", scope, indent);
                        break;
                    default:
                        if (def.Family != BlockFamily.Operation) { Errors.Add(new($"{def.Title} is not started by an event", id)); return; }
                        // A listener puts back what it changed when it stops, so it may only call
                        // operations whose value can be put back (the runtime refuses the rest).
                        if (!scope.IsRun && def.Safety != Safety.Read && !def.Type.StartsWith("user.", StringComparison.Ordinal)
                            && !Runtime.EditJournal.Restorable.Contains(def.Tool ?? ""))
                            Errors.Add(new($"An event box can't start {def.Title}: what it changes can't be put back when the patch stops. Start it from On run", id));
                        var args = new List<string>();
                        foreach (var p in def.Inputs.Where(p => p.Kind == PortKind.Value))
                        {
                            bool wired = _wires.Any(w => w.ToBlock == id && w.ToPort == p.Name);
                            if (!wired && b.Params[p.Name] is null)
                            {
                                if (p.Required) Errors.Add(new($"{def.Title} needs {p.Label}: set it on the box or wire a value", id));
                                continue;
                            }
                            args.Add($"{Key(p.Name)}: {Expr(id, p.Name, scope)}");
                        }
                        string call = $"nota.{def.Tool}({{ {string.Join(", ", args)} }})";
                        Line(_wires.Any(w => w.FromBlock == id && w.FromPort == "result") ? $"var r_{Ident(id)} = {call};" : call + ";", id, indent);
                        scope.Ran.Add(id);
                        Follow(id, "done", scope, indent);
                        break;
                }
            }
            finally { scope.Path.Remove(id); }
        }

        // The expression for a value input: its wire, else the value set on the box, else the default.
        private string Expr(string id, string port, Scope scope, HashSet<string>? visiting = null)
        {
            var (b, def) = _boxes[id];
            var wire = _wires.FirstOrDefault(w => w.ToBlock == id && w.ToPort == port);
            if (wire is null)
            {
                var node = b.Params[port] ?? def.Input(port)?.Default;
                return node is null ? "undefined" : node.ToJsonString();
            }
            return Out(wire.FromBlock, wire.FromPort, scope, visiting ?? []);
        }

        private string Out(string id, string port, Scope scope, HashSet<string> visiting)
        {
            var (b, def) = _boxes[id];
            if (def.Family == BlockFamily.Event)
            {
                if (scope.Event == id) return "ev." + port;
                Errors.Add(new($"{def.Title}'s {port} is only there in what that event starts", id));
                return "undefined";
            }
            if (def.Family == BlockFamily.Operation)
            {
                if (scope.Ran.Contains(id)) return "r_" + Ident(id);
                Errors.Add(new($"The result of {def.Title} is used before it runs: start it earlier on this path", id));
                return "undefined";
            }
            if (def.Type is "logic.forEach" or "logic.repeat")
            {
                if (scope.Loops.TryGetValue(id, out var v))
                    return port == "item" ? $"list_{v}[i_{v}]" : $"i_{v}";
                Errors.Add(new($"{def.Title}'s {port} is only there inside Each", id));
                return "undefined";
            }
            if (!visiting.Add(id)) { Errors.Add(new("Values go round in a loop through this box", id)); return "undefined"; }
            try
            {
                string E(string p) => Expr(id, p, scope, visiting);
                string op = (string?)b.Params["op"] ?? (string?)def.Input("op")?.Default ?? "";
                return def.Type switch
                {
                    "logic.math" => op switch
                    {
                        "mod" => $"__mod({E("a")}, {E("b")})",
                        "min" => $"Math.min({E("a")}, {E("b")})",
                        "max" => $"Math.max({E("a")}, {E("b")})",
                        "power" => $"Math.pow({E("a")}, {E("b")})",
                        _ => $"({E("a")} {Js(op)} {E("b")})",
                    },
                    "logic.compare" => op switch
                    {
                        "=" => $"__eq({E("a")}, {E("b")})",
                        "≠" => $"!__eq({E("a")}, {E("b")})",
                        _ => $"({E("a")} {Js(op)} {E("b")})",
                    },
                    "logic.and" => $"(!!{E("a")} && !!{E("b")})",
                    "logic.or" => $"(!!{E("a")} || !!{E("b")})",
                    "logic.not" => $"!{E("a")}",
                    "value.number" or "value.text" or "value.yesNo" or "value.track" => E("value"),
                    "value.random" => $"__random({E("min")}, {E("max")})",
                    "value.param" => scope.IsRun ? "args." + ParamName(b) : Bad(id, "A tool parameter is only there in what On run starts"),
                    "value.get" => $"__get({E("from")}, {E("path")})",
                    "list.make" => "[" + string.Join(", ", new[] { "a", "b", "c", "d" }
                        .Where(p => _wires.Any(w => w.ToBlock == id && w.ToPort == p) || b.Params[p] is not null).Select(E)) + "]",
                    "list.range" => $"__range({E("count")})",
                    "list.length" => $"({E("list")} || []).length",
                    "list.get" => $"({E("list")} || [])[{E("index")}]",
                    _ => Bad(id, $"{def.Title} gives no value"),
                };
            }
            finally { visiting.Remove(id); }
        }

        private string Bad(string id, string message)
        {
            Errors.Add(new(message, id));
            return "undefined";
        }

        private static string Js(string op) => op switch
        {
            "−" => "-",
            "×" => "*",
            "÷" => "/",
            "≤" => "<=",
            "≥" => ">=",
            _ => op,
        };

        private static string ParamName(PatchBlock b)
        {
            string name = Ident((string?)b.Params["name"] ?? "amount");
            return name.Length == 0 || char.IsDigit(name[0]) ? "p" + name : name;
        }

        private static string ParamHelper(PatchBlock b)
        {
            string N(string key, string def) => b.Params[key]?.ToJsonString() ?? def;
            return ((string?)b.Params["kind"] ?? "number") switch
            {
                "int" => $"int({N("min", "0")}, {N("max", "1")}, {N("default", "0")})",
                "yesNo" => $"yesNo({N("default", "false")})",
                "text" => $"text({N("default", "\"\"")})",
                "track" => "track()",
                _ => $"number({N("min", "0")}, {N("max", "1")}, {N("default", "0")})",
            };
        }

        private static string Key(string name) => NotIdent().IsMatch(name) ? Str(name) : name;
        private static string Str(string s) => JsonSerializer.Serialize(s);
        private static string Escape(string s) => s.Replace("\n", " ");
    }

    /// <summary>The helpers a lowered patch uses, run with it (kept out of Show as script's text
    /// lines: appended after the script, so the lines stay the patch's).</summary>
    public const string Helpers = """

        function __eq(a, b) { return a == b; }
        function __mod(a, b) { return ((a % b) + b) % b; }
        function __random(lo, hi) { return lo + Math.random() * (hi - lo); }
        function __range(n) { var r = []; for (var i = 0; i < n; i++) r.push(i); return r; }
        function __get(o, path) {
          var parts = String(path).split('.').filter(function (p) { return p.length > 0; });
          for (var i = 0; i < parts.length && o != null; i++) o = o[parts[i]];
          return o;
        }
        """;
}
