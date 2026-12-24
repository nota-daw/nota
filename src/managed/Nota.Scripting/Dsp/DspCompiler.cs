// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// DspCompiler — turns a DSP script (specs/127 contracts/dsp-script.md) into a device program
// (contracts/device-program.md). One pass over the Acornima AST: the device shape, its
// parameters, top-level constants, state, buffers and tables here; statements and
// expressions in DspCompiler.Code.cs. Anything outside the subset is refused with the
// contract's message, line and column; the engine's verifier is the second line of defence.

using Acornima;
using Acornima.Ast;

namespace Nota.Scripting.Dsp;

public sealed record DspDiagnostic(int Line, int Column, string Message)
{
    // In a device patch: the box (or wire, "a.out → b.in") an error belongs to. A formula's or a
    // script box's error keeps its own line and column; any other box's has line 0.
    public string? Block { get; init; }
    public string? Wire { get; init; }

    public override string ToString()
    {
        string at = Line > 0 ? $"Line {Line}, col {Column}: {Message}" : Message;
        return Block is { } b ? $"{b}: {at}" : Wire is { } w ? $"{w}: {at}" : at;
    }
}

public sealed class DspCompileResult
{
    public DspProgram? Program { get; init; }
    public byte[] Bytes { get; init; } = Array.Empty<byte>();
    public IReadOnlyList<DspDiagnostic> Errors { get; init; } = Array.Empty<DspDiagnostic>();
    public bool Ok => Program is not null && Errors.Count == 0;
}

internal sealed class DspError(Node? at, string message) : Exception(message)
{
    public Node? At { get; } = at;
}

public sealed partial class DspCompiler
{
    public const int MaxParams = 64;
    public const int MaxLoop = 256;

    private readonly DspIntrinsics _lib;
    private readonly DspProgram _program;
    private readonly Dictionary<string, DspParam> _params = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _paramTables = new(StringComparer.Ordinal); // noteValue → beats table
    private readonly Dictionary<string, int> _state = new(StringComparer.Ordinal);        // device state slots
    private readonly Dictionary<string, Expression> _consts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Index, bool Table)> _buffers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IFunction> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _voiceState = new(StringComparer.Ordinal);    // instrument voice state slots
    private readonly Dictionary<string, int> _samples = new(StringComparer.Ordinal);       // instrument sample slots
    private uint _siteSlots;
    private bool _sidechain;
    private bool _midi;
    private bool _instrument;

    public const int MaxVoices = 64;
    public const int MaxSamples = 8;

    private static readonly System.Text.RegularExpressions.Regex MidiKindPattern =
        new(@"\bkind\s*:\s*[""']midi[""']", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex InstrumentKindPattern =
        new(@"\bkind\s*:\s*[""']instrument[""']", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Whether a script declares a MIDI effect (kind: "midi"): which library it compiles against.</summary>
    public static bool IsMidi(string source) => KindOf(source) == 1;

    /// <summary>The device kind a script declares: 0 audio effect, 1 MIDI effect, 2 instrument.
    /// Which library it compiles against.</summary>
    public static int KindOf(string source) =>
        Nota.Application.Patches.PatchDocument.Looks(source) ? Patches.DevicePatchCompiler.KindOf(source)
        : InstrumentKindPattern.IsMatch(source) ? 2 : MidiKindPattern.IsMatch(source) ? 1 : 0;

    private DspCompiler(DspIntrinsics lib)
    {
        _lib = lib;
        _program = new DspProgram();
    }

    /// <summary>Check and compile <paramref name="source"/>. Never throws.</summary>
    public static DspCompileResult Compile(string source, DspIntrinsics lib) => Compile(source, lib, []);

    internal static DspCompileResult Compile(string source, DspIntrinsics lib, IReadOnlyList<uint> slotIds)
    {
        // A device patch compiles through the script it lowers to (contracts/patch-format.md).
        if (Nota.Application.Patches.PatchDocument.Looks(source)) return Patches.DevicePatchCompiler.Compile(source, lib, slotIds);
        Module module;
        try
        {
            module = new Parser(new ParserOptions { Tolerant = false }).ParseModule(source);
        }
        catch (ParseErrorException e)
        {
            return Fail(e.LineNumber, e.Column + 1, e.Description);
        }
        try
        {
            var compiler = new DspCompiler(lib);
            compiler._program.SlotIds.AddRange(slotIds);
            var built = compiler.Build(module);
            // The card layout goes into the program too (it decides the fingerprint, not the sound).
            if (built.Ok && Devices.CustomCardLayout.Json(source) is { } card)
            {
                built.Program!.Card = card.ToJsonString();
                built = new DspCompileResult { Program = built.Program, Bytes = built.Program.ToBytes() };
            }
            return built;
        }
        catch (DspError e)
        {
            var loc = e.At?.Location.Start;
            return Fail(loc?.Line ?? 1, (loc?.Column ?? 0) + 1, e.Message);
        }
    }

    private static DspCompileResult Fail(int line, int column, string message) =>
        new() { Errors = new[] { new DspDiagnostic(line, column, message) } };

    // ---- the device shape ------------------------------------------------------------

    private DspCompileResult Build(Module module)
    {
        ObjectExpression? device = null;
        var topLevel = new List<VariableDeclaration>();
        foreach (var statement in module.Body)
        {
            switch (statement)
            {
                case ExportDefaultDeclaration { Declaration: CallExpression call } when IsName(call.Callee, "device"):
                    if (call.Arguments.Count != 1 || call.Arguments[0] is not ObjectExpression obj)
                        throw new DspError(call, "device() takes one { … } with the device's parts.");
                    device = obj;
                    break;
                case VariableDeclaration v:
                    topLevel.Add(v);
                    break;
                case FunctionDeclaration f when f.Id is not null:
                    if (f.Async || f.Generator) throw new DspError(f, (f.Async ? "async" : "yield") + " is not available in a device.");
                    _functions[f.Id.Name] = f;
                    break;
                case ImportDeclaration i:
                    throw new DspError(i, "Unknown name \"import\".");
                case EmptyStatement:
                    break;
                default:
                    throw new DspError(statement, "Only declarations and export default device({ … }) belong at the top of a device.");
            }
        }
        if (device is null) throw new DspError(null, "A device ends with export default device({ … }).");

        var parts = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var p in device.Properties)
        {
            if (p is not Property { Computed: false } prop || KeyName(prop.Key) is not string key)
                throw new DspError(p, "Objects cannot be created in a device.");
            parts[key] = prop.Value;
        }
        foreach (var key in parts.Keys)
            if (key is not ("kind" or "name" or "params" or "inputs" or "latency" or "card" or "init" or "block" or "process"
                or "onNote" or "onNoteOff" or "onCC" or "onTick" or "voices" or "voice"))
                throw new DspError(parts[key], $"Unknown name \"{key}\".");

        string kind = parts.TryGetValue("kind", out var k) ? Text(k) : "audio";
        if (kind is not ("audio" or "midi" or "instrument")) throw new DspError(k, "kind is \"audio\", \"midi\" or \"instrument\".");
        _midi = kind == "midi";
        _instrument = kind == "instrument";
        _program.Kind = (byte)(_instrument ? 2 : _midi ? 1 : 0);
        // Each kind's own parts: an audio effect's in a MIDI effect, or the other way round.
        foreach (var (key, node) in parts)
        {
            if (!_instrument && key is "voices" or "voice")
                throw new DspError(node, $"{key} belongs to instruments: kind: \"instrument\".");
            if (_instrument && key is "process" or "block" or "inputs" or "latency")
                throw new DspError(node, key == "process"
                    ? "An instrument plays its voices: write process() inside voice: { process() { … } }."
                    : $"{key} belongs to audio effects; an instrument has init(), voices and voice: {{ … }}.");
            if (_instrument && key is "onNote" or "onNoteOff" or "onCC" or "onTick")
                throw new DspError(node, $"{key} belongs to MIDI effects; an instrument's voice has noteOn(), noteOff() and process().");
            if (_midi && key is "process" or "block" or "inputs" or "latency")
                throw new DspError(node, $"{key} belongs to audio effects; a MIDI effect has onNote(n), onNoteOff(n) and onTick(t).");
            if (!_midi && !_instrument && key is "onNote" or "onNoteOff" or "onCC" or "onTick")
                throw new DspError(node, $"{key} belongs to MIDI effects: kind: \"midi\".");
            if (key == "onCC")
                throw new DspError(node, "Controllers do not reach MIDI effects yet: onCC is not available in this version.");
        }

        _program.Name = parts.TryGetValue("name", out var n) ? Text(n) : "Custom";
        return _instrument ? BuildInstrument(parts, topLevel) : _midi ? BuildMidi(parts, topLevel) : BuildDevice(parts, topLevel);
    }

    private DspCompileResult BuildInstrument(Dictionary<string, Node> parts, List<VariableDeclaration> topLevel)
    {
        foreach (var v in topLevel) ReadTopLevel(v);
        if (parts.TryGetValue("params", out var ps)) ReadParams(ps);
        double voices = parts.TryGetValue("voices", out var vc) ? ConstOf(vc) : 8;
        if (voices != Math.Floor(voices) || voices is < 1 or > MaxVoices)
            throw new DspError(vc, "voices is a whole number from 1 to 64.");
        _program.Voices = (byte)voices;
        if (!parts.TryGetValue("voice", out var voiceNode) || voiceNode is not ObjectExpression voice)
            throw new DspError(parts.GetValueOrDefault("voice"), "An instrument plays a voice: voice: { process() { … } }.");
        var voiceParts = new Dictionary<string, IFunction>(StringComparer.Ordinal);
        foreach (var p in voice.Properties)
        {
            if (p is not Property { Computed: false } prop || KeyName(prop.Key) is not string key)
                throw new DspError(p, "Objects cannot be created in a device.");
            if (key is not ("noteOn" or "noteOff" or "process"))
                throw new DspError(prop.Key, $"A voice has noteOn(), noteOff() and process(), not \"{key}\".");
            voiceParts[key] = Function(prop.Value, key);
        }
        if (!voiceParts.TryGetValue("process", out var process))
            throw new DspError(voice, "A voice needs process(): it returns the voice's sound, one number or [l, r].");

        var init = parts.TryGetValue("init", out var i) ? Function(i, "init") : null;
        if (init is not null) CollectInitState(init);
        // Identifiers a voice's noteOn assigns without declaring them: one copy per voice.
        if (voiceParts.TryGetValue("noteOn", out var on)) CollectVoiceState(on);
        if (init is not null) CompileEntry(DspRole.Init, init);
        if (voiceParts.TryGetValue("noteOn", out on)) CompileEntry(DspRole.VoiceOn, on);
        if (voiceParts.TryGetValue("noteOff", out var off)) CompileEntry(DspRole.VoiceOff, off);
        CompileEntry(DspRole.VoiceProcess, process);

        byte[] bytes = _program.ToBytes();
        return new DspCompileResult { Program = _program, Bytes = bytes };
    }

    /// <summary>Identifiers assigned in voice.noteOn without a declaration become voice state.</summary>
    private void CollectVoiceState(IFunction noteOn)
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in Walk((Node)noteOn.Body))
        {
            if (node is VariableDeclarator { Id: Identifier d }) declared.Add(d.Name);
            if (node is AssignmentExpression { Left: Identifier t } && !declared.Contains(t.Name) && !Taken(t.Name)
                && !_voiceState.ContainsKey(t.Name))
            {
                _voiceState[t.Name] = _program.VoiceState.Count;
                _program.VoiceState.Add(0);
                _program.VoiceStateNames.Add(t.Name);
            }
        }
    }

    private DspCompileResult BuildDevice(Dictionary<string, Node> parts, List<VariableDeclaration> topLevel)
    {
        foreach (var v in topLevel) ReadTopLevel(v);
        if (parts.TryGetValue("inputs", out var inputs))
        {
            if (inputs is not ObjectExpression io) throw new DspError(inputs, "inputs is { sidechain: true } or { sidechain: false }.");
            foreach (var p in io.Properties)
                if (p is Property { Key: var key, Value: var v } && KeyName(key) == "sidechain") _sidechain = v is BooleanLiteral { Value: true };
                else throw new DspError(p, "inputs is { sidechain: true } or { sidechain: false }.");
        }
        if (parts.TryGetValue("params", out var ps)) ReadParams(ps);
        if (parts.TryGetValue("latency", out var lat)) _program.Latency = (uint)Math.Clamp(Math.Round(ConstOf(lat)), 0, 1 << 20);

        var init = parts.TryGetValue("init", out var i) ? Function(i, "init") : null;
        var block = parts.TryGetValue("block", out var b) ? Function(b, "block") : null;
        var process = parts.TryGetValue("process", out var p2) ? Function(p2, "process") : null;
        if (init is not null) CollectInitState(init);

        if (init is not null) CompileEntry(DspRole.Init, init);
        if (block is not null) CompileEntry(DspRole.Block, block);
        if (process is not null) CompileEntry(DspRole.Process, process);
        else CompileEntry(DspRole.Process, null); // pass-through

        byte[] bytes = _program.ToBytes();
        return new DspCompileResult { Program = _program, Bytes = bytes };
    }

    private DspCompileResult BuildMidi(Dictionary<string, Node> parts, List<VariableDeclaration> topLevel)
    {
        foreach (var v in topLevel) ReadTopLevel(v);
        if (parts.TryGetValue("params", out var ps)) ReadParams(ps);

        var init = parts.TryGetValue("init", out var i) ? Function(i, "init") : null;
        if (init is not null) CollectInitState(init);
        if (init is not null) CompileEntry(DspRole.Init, init);
        // A missing onNote passes notes through; a missing onNoteOff releases what onNote started.
        foreach (var (key, role) in new[] { ("onTick", DspRole.OnTick), ("onNote", DspRole.OnNote), ("onNoteOff", DspRole.OnNoteOff) })
            if (parts.TryGetValue(key, out var fn)) CompileEntry(role, Function(fn, key));

        byte[] bytes = _program.ToBytes();
        return new DspCompileResult { Program = _program, Bytes = bytes };
    }

    private static IFunction Function(Node node, string role) => node switch
    {
        IFunction { Async: true } f => throw new DspError((Node)f, "async is not available in a device."),
        IFunction { Generator: true } f => throw new DspError((Node)f, "yield is not available in a device."),
        IFunction f => f,
        _ => throw new DspError(node, $"{role} is a function: {role}() {{ … }}."),
    };

    // ---- parameters ------------------------------------------------------------------

    private static readonly string[] NoteValues =
        { "1/1", "1/2", "1/4", "1/8", "1/16", "1/32", "1/2.", "1/4.", "1/8.", "1/16.", "1/4t", "1/8t", "1/16t" };

    private static double BeatsOf(string value)
    {
        bool dotted = value.EndsWith('.'), triplet = value.EndsWith('t');
        string core = value.TrimEnd('.', 't');
        double d = double.Parse(core[2..], System.Globalization.CultureInfo.InvariantCulture);
        double beats = 4.0 / d;
        return dotted ? beats * 1.5 : triplet ? beats * 2.0 / 3.0 : beats;
    }

    private void ReadParams(Node node)
    {
        if (node is not ObjectExpression obj) throw new DspError(node, "params is { name: percent(50), … }.");
        foreach (var prop in obj.Properties)
        {
            if (prop is not Property { Computed: false } p || KeyName(p.Key) is not string name)
                throw new DspError(prop, "Objects cannot be created in a device.");
            if (_params.Count >= MaxParams) throw new DspError(prop, "A device has at most 64 parameters.");
            if (Taken(name)) throw new DspError(p.Key, $"\"{name}\" is already used.");
            Node value = p.Value;
            string description = "";
            if (value is CallExpression { Callee: MemberExpression { Computed: false, Property: Identifier { Name: "describe" } } m } d)
            {
                if (d.Arguments.Count != 1) throw new DspError(d, "describe takes one text.");
                description = Text(d.Arguments[0]);
                value = m.Object;
            }
            if (value is not CallExpression { Callee: Identifier helper } call)
                throw new DspError(value, "A parameter is percent(…), db(…), hz(…), ms(…), cents(…), noteValue(…), number(…), int(…), choice(…) or toggle(…).");
            var args = call.Arguments;
            double A(int i, double def) => i < args.Count ? ConstOf(args[i]) : def;
            uint id = DspParam.IdOf(name);
            int index = _program.SlotIds.IndexOf(id);
            if (index < 0)
            {
                index = _program.SlotIds.Count;
                if (index >= MaxParams) throw new DspError(prop, "All 64 automation slots are in use or reserved.");
                _program.SlotIds.Add(id);
            }
            byte slot = (byte)index;
            var none = Array.Empty<string>();
            DspParam param = helper.Name switch
            {
                "percent" => new(name, id, slot, 0, 1, A(0, 0) / 100.0, DspCurve.Linear, "%", none, "percent"),
                "db" => new(name, id, slot, A(1, -60), A(2, 12), A(0, 0), DspCurve.Linear, "dB", none, "db"),
                "hz" => new(name, id, slot, A(1, 20), A(2, 20000), A(0, 1000), DspCurve.Exponential, "Hz", none, "hz"),
                "ms" => new(name, id, slot, A(1, 0), A(2, 2000), A(0, 100), DspCurve.Linear, "ms", none, "ms"),
                "cents" => new(name, id, slot, -1200, 1200, A(0, 0), DspCurve.Linear, "ct", none, "cents"),
                "number" => new(name, id, slot, A(1, 0), A(2, 1), A(0, 0), DspCurve.Linear,
                    args.Count > 3 ? Text(args[3]) : "", none, "number"),
                "int" => new(name, id, slot, A(1, 0), A(2, 127), A(0, 0), DspCurve.Stepped, "", none, "int"),
                "toggle" => new(name, id, slot, 0, 1, args.Count > 0 && ConstOf(args[0]) != 0 ? 1 : 0, DspCurve.Toggle, "", none, "toggle"),
                "choice" => Choice(name, id, slot, call),
                "noteValue" => NoteValue(name, id, slot, call),
                _ => throw new DspError(helper, $"Unknown name \"{helper.Name}\"."),
            };
            if (!(param.Max >= param.Min)) throw new DspError(call, "A parameter's maximum is below its minimum.");
            param = param with { Default = Math.Clamp(param.Default, param.Min, param.Max) };
            param.Description = description;
            _params[name] = param;
            _program.Params.Add(param);
        }
    }

    private DspParam Choice(string name, uint id, byte slot, CallExpression call)
    {
        if (call.Arguments.Count < 1 || call.Arguments[0] is not ArrayExpression list || list.Elements.Count == 0)
            throw new DspError(call, "choice takes a list of labels: choice([\"Soft\", \"Hard\"]).");
        var labels = list.Elements.Select(e => Text(e!)).ToList();
        double def = 0;
        if (call.Arguments.Count > 1)
            def = call.Arguments[1] is StringLiteral s ? Math.Max(0, labels.IndexOf(s.Value)) : ConstOf(call.Arguments[1]);
        return new DspParam(name, id, slot, 0, labels.Count - 1, def, DspCurve.Stepped, "", labels, "choice");
    }

    private DspParam NoteValue(string name, uint id, byte slot, CallExpression call)
    {
        string def = call.Arguments.Count > 0 ? Text(call.Arguments[0]) : "1/8";
        int index = Array.IndexOf(NoteValues, def);
        if (index < 0) throw new DspError(call, $"noteValue is one of {string.Join(", ", NoteValues)}.");
        // Reading the parameter gives beats: a table maps the picked step to its length.
        _paramTables[name] = _program.Buffers.Count;
        _program.Buffers.Add(new DspBuffer(1, 1, NoteValues.Length, NoteValues.Select(v => (float)BeatsOf(v)).ToArray()));
        return new DspParam(name, id, slot, 0, NoteValues.Length - 1, index, DspCurve.Stepped, "", NoteValues, "noteValue");
    }

    // ---- top-level declarations ------------------------------------------------------

    private void ReadTopLevel(VariableDeclaration v)
    {
        foreach (var d in v.Declarations)
        {
            if (d.Id is not Identifier id) throw new DspError(d, "Lists cannot be created while the device runs.");
            string name = id.Name;
            if (Taken(name)) throw new DspError(id, $"\"{name}\" is already used.");
            if (v.Kind == VariableDeclarationKind.Let || v.Kind == VariableDeclarationKind.Var)
            {
                double init = d.Init is null ? 0 : ConstOf(d.Init);
                _state[name] = _program.State.Count;
                _program.State.Add(init);
                _program.StateNames.Add(name);
                continue;
            }
            if (d.Init is CallExpression { Callee: Identifier { Name: "buffer" } } bc)
            {
                double seconds = bc.Arguments.Count > 0 ? ConstOf(bc.Arguments[0]) : 1.0;
                int channels = bc.Arguments.Count > 1 ? (int)ConstOf(bc.Arguments[1]) : 1;
                if (seconds <= 0 || channels is < 1 or > 2) throw new DspError(bc, "buffer(seconds, channels) takes a length above 0 and 1 or 2 channels.");
                _buffers[name] = (_program.Buffers.Count, false);
                _program.Buffers.Add(new DspBuffer(0, (byte)channels, seconds, Array.Empty<float>()));
                continue;
            }
            if (d.Init is CallExpression { Callee: Identifier { Name: "sample" } } sc)
            {
                if (!_instrument) throw new DspError(sc, "Samples belong to instruments: kind: \"instrument\".");
                if (sc.Arguments.Count > 0) throw new DspError(sc, "sample() takes nothing: the user loads the sound on the device.");
                if (_samples.Count >= MaxSamples) throw new DspError(sc, "An instrument has at most 8 samples.");
                _samples[name] = _samples.Count;
                _program.SampleNames.Add(name);
                continue;
            }
            if (d.Init is CallExpression { Callee: Identifier { Name: "table" } } tc)
            {
                _buffers[name] = (_program.Buffers.Count, true);
                _program.Buffers.Add(Table(tc));
                continue;
            }
            if (d.Init is IFunction f)
            {
                _functions[name] = f;
                continue;
            }
            if (d.Init is null) throw new DspError(d, "A constant needs a value.");
            _consts[name] = d.Init;
        }
    }

    private DspBuffer Table(CallExpression call)
    {
        if (call.Arguments.Count < 1) throw new DspError(call, "table(size, i => value) takes a size.");
        int size = (int)ConstOf(call.Arguments[0]);
        if (size is < 1 or > 65536) throw new DspError(call, "A table has 1 to 65,536 entries.");
        var values = new float[size];
        if (call.Arguments.Count > 1)
        {
            if (call.Arguments[1] is not ArrowFunctionExpression { Params.Count: 1, Params: var ps } fill || ps[0] is not Identifier index)
                throw new DspError(call.Arguments[1], "A table is filled by a function of its index: i => …");
            Expression body = fill.Body switch
            {
                Expression e => e,
                FunctionBody { Body.Count: 1 } fb when fb.Body[0] is ReturnStatement { Argument: Expression r } => r,
                _ => throw new DspError(fill, "A table's fill is one expression: i => sin(tau * i / 1024)."),
            };
            for (int i = 0; i < size; i++)
                values[i] = (float)ConstOf(body, new Dictionary<string, double> { [index.Name] = i });
        }
        return new DspBuffer(1, 1, size, values);
    }

    /// <summary>Identifiers assigned in init without a declaration become device state.</summary>
    private void CollectInitState(IFunction init)
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in Walk((Node)init.Body))
        {
            if (node is VariableDeclarator { Id: Identifier d }) declared.Add(d.Name);
            if (node is AssignmentExpression { Left: Identifier t } && !declared.Contains(t.Name) && !Taken(t.Name)
                && !_state.ContainsKey(t.Name))
            {
                _state[t.Name] = _program.State.Count;
                _program.State.Add(0);
                _program.StateNames.Add(t.Name);
            }
        }
    }

    private bool Taken(string name) => _params.ContainsKey(name) || _state.ContainsKey(name) || _consts.ContainsKey(name)
        || _buffers.ContainsKey(name) || _functions.ContainsKey(name) || _voiceState.ContainsKey(name) || _samples.ContainsKey(name);

    // ---- constants -------------------------------------------------------------------

    /// <summary>The value of an expression known when the program is made, or a refusal.</summary>
    private double ConstOf(Node node, Dictionary<string, double>? vars = null) =>
        TryConst(node, vars, 0) ?? throw new DspError(node, "This must be a fixed number here.");

    private double? TryConst(Node node, Dictionary<string, double>? vars, int depth)
    {
        if (depth > 64) return null;
        switch (node)
        {
            case NumericLiteral n: return n.Value;
            case BooleanLiteral b: return b.Value ? 1 : 0;
            case ParenthesizedExpression p: return TryConst(p.Expression, vars, depth + 1);
            case Identifier id:
                if (vars is not null && vars.TryGetValue(id.Name, out double v)) return v;
                if (Local(id.Name) is not null || _params.ContainsKey(id.Name) || _state.ContainsKey(id.Name)
                    || _voiceState.ContainsKey(id.Name))
                    return null;
                if (DspIntrinsics.Constants.TryGetValue(id.Name, out double c)) return c;
                if (_consts.TryGetValue(id.Name, out var e)) return TryConst(e, vars, depth + 1);
                return null;
            case UnaryExpression { Operator: Operator.UnaryNegation } u: return -TryConst(u.Argument, vars, depth + 1);
            case UnaryExpression { Operator: Operator.UnaryPlus } u: return TryConst(u.Argument, vars, depth + 1);
            case BinaryExpression bin:
            {
                double? l = TryConst(bin.Left, vars, depth + 1), r = TryConst(bin.Right, vars, depth + 1);
                if (l is null || r is null) return null;
                return Fold(bin.Operator, l.Value, r.Value);
            }
            case CallExpression call when CalleeName(call.Callee) is string fn && DspIntrinsics.Builtins.TryGetValue(fn, out var bi)
                && call.Arguments.Count == bi.Args:
            {
                var a = call.Arguments.Select(x => TryConst(x, vars, depth + 1)).ToArray();
                if (a.Any(x => x is null)) return null;
                return FoldCall(bi.Op, a.Select(x => x!.Value).ToArray());
            }
            default: return null;
        }
    }

    private static double? Fold(Operator op, double l, double r) => op switch
    {
        Operator.Addition => l + r,
        Operator.Subtraction => l - r,
        Operator.Multiplication => l * r,
        Operator.Division => r == 0 ? 0 : l / r,
        Operator.Remainder => r == 0 ? 0 : l % r,
        Operator.Exponentiation => Math.Pow(l, r),
        _ => null,
    };

    private static double? FoldCall(DspOp op, double[] a) => op switch
    {
        DspOp.Sin => Math.Sin(a[0]), DspOp.Cos => Math.Cos(a[0]), DspOp.Tan => Math.Tan(a[0]), DspOp.Tanh => Math.Tanh(a[0]),
        DspOp.Exp => Math.Exp(a[0]), DspOp.Log => a[0] > 0 ? Math.Log(a[0]) : 0, DspOp.Sqrt => a[0] > 0 ? Math.Sqrt(a[0]) : 0,
        DspOp.Abs => Math.Abs(a[0]), DspOp.Floor => Math.Floor(a[0]), DspOp.Ceil => Math.Ceiling(a[0]),
        DspOp.Round => Math.Round(a[0], MidpointRounding.AwayFromZero), DspOp.Pow => Math.Pow(a[0], a[1]),
        DspOp.Min => Math.Min(a[0], a[1]), DspOp.Max => Math.Max(a[0], a[1]),
        DspOp.Clamp => Math.Max(a[1], Math.Min(a[2], a[0])),
        DspOp.Wrap => a[1] == 0 ? 0 : a[0] - a[1] * Math.Floor(a[0] / a[1]),
        _ => null,
    };

    // ---- helpers ---------------------------------------------------------------------

    private static bool IsName(Node n, string name) => n is Identifier id && id.Name == name;

    private static string? KeyName(Node key) => key switch
    {
        Identifier id => id.Name,
        StringLiteral s => s.Value,
        _ => null,
    };

    private static string? CalleeName(Node callee) => callee switch
    {
        Identifier id => id.Name,
        MemberExpression { Object: Identifier { Name: "Math" }, Property: Identifier p, Computed: false } => p.Name,
        _ => null,
    };

    private static string Text(Node node) => node is StringLiteral s ? s.Value
        : throw new DspError(node, "This must be a text in quotes here.");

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
