// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// DspCompiler, the code: entry points, statements and expressions into register code.
// Registers are handed out like a stack: a statement's temporaries are freed when it ends,
// a block's locals when the block ends. Helper functions are inlined (recursion refused),
// `for` loops with a fixed count of at most 256 become one `loop` instruction, `if` and
// `?:` become forward jumps. Constants fold; a multiply or add by a constant fuses.

using Acornima;
using Acornima.Ast;

namespace Nota.Scripting.Dsp;

public sealed partial class DspCompiler
{
    private const int MaxRegisters = 256;
    private const int MaxLoopDepth = 4;

    private sealed class Inline
    {
        public required string Name { get; init; }
        public required int Result { get; init; }
        public required int LoopDepth { get; init; }
        public List<int> Exits { get; } = new();
    }

    private sealed class Frame
    {
        public int Top;
        public int Max;
        public int LoopDepth;
        public DspRole Role;
        public Node? At;
        public List<Dictionary<string, int>> Scopes { get; } = new() { new(StringComparer.Ordinal) };
        public HashSet<int> Counters { get; } = new();
        public List<Inline> Inlines { get; } = new();
        public Dictionary<string, Rec> Records { get; } = new(StringComparer.Ordinal);
    }

    private Frame _f = new();
    private readonly Dictionary<long, uint> _constIndex = new();

    // ---- entries ---------------------------------------------------------------------

    private void CompileEntry(DspRole role, IFunction? fn)
    {
        _f = new Frame { Role = role, At = fn as Node };
        int start = _program.Code.Count;
        if (fn is not null && IsEventRole(role)) BindEventParam(role, fn);
        if (IsVoiceRole(role)) _f.Records["note"] = new Rec(RecordKind.Voice, -1, 0);
        if (fn is not null)
        {
            int inputs = role == DspRole.Process ? (_sidechain ? 4 : 2) : IsEventRole(role) ? fn.Params.Count : 0;
            if (fn.Params.Count > inputs)
                throw new DspError(fn.Params[inputs], role == DspRole.Process
                    ? "process takes (l, r)" + (_sidechain ? " and the sidechain (sl, sr)." : "; declare inputs: { sidechain: true } for two more.")
                    : $"{RoleName(role)}() takes no values.");
            for (int i = 0; i < fn.Params.Count && !IsEventRole(role); i++)
            {
                if (fn.Params[i] is not Identifier p) throw new DspError(fn.Params[i], "Lists cannot be created while the device runs.");
                int reg = Temp();
                Emit(DspOp.Ldin, reg, 0, 0, (uint)i);
                Declare(p, reg);
            }
            switch (fn.Body)
            {
                case FunctionBody body:
                    foreach (var s in body.Body) Statement(s);
                    break;
                case Expression e: // an arrow with an expression body returns it
                    ReturnValue(e, e);
                    break;
            }
        }
        if (_program.Code.Count == start) Emit(DspOp.Nop);
        _program.Entries.Add(new DspEntry(role, (ushort)Math.Max(1, _f.Max), (uint)start, (uint)(_program.Code.Count - start)));
    }

    private static string RoleName(DspRole role) => role switch
    {
        DspRole.Init => "init",
        DspRole.Block => "block",
        DspRole.OnNote => "onNote",
        DspRole.OnNoteOff => "onNoteOff",
        DspRole.OnTick => "onTick",
        DspRole.OnCc => "onCC",
        DspRole.VoiceOn => "voice.noteOn",
        DspRole.VoiceOff => "voice.noteOff",
        DspRole.VoiceProcess => "voice.process",
        _ => "process",
    };

    // ---- registers, constants, code --------------------------------------------------

    private int Temp()
    {
        int r = _f.Top++;
        if (_f.Top > MaxRegisters)
            throw new DspError(_f.At, "This needs too many values at once; split it into smaller steps.");
        _f.Max = Math.Max(_f.Max, _f.Top);
        return r;
    }

    private int Emit(DspOp op, int a = 0, int b = 0, int c = 0, uint imm = 0)
    {
        _program.Code.Add(new DspInstr(op, (byte)a, (byte)b, (byte)c, imm));
        return _program.Code.Count - 1;
    }

    private void Patch(int at, uint imm) => _program.Code[at] = _program.Code[at] with { Imm = imm };

    private uint Const(double v)
    {
        long bits = BitConverter.DoubleToInt64Bits(v);
        if (_constIndex.TryGetValue(bits, out uint i)) return i;
        i = (uint)_program.Constants.Count;
        _program.Constants.Add(v);
        _constIndex[bits] = i;
        return i;
    }

    private int LoadConst(double v)
    {
        int r = Temp();
        Emit(DspOp.Ldc, r, 0, 0, Const(v));
        return r;
    }

    private void Mark(Node node)
    {
        var loc = node.Location.Start;
        var line = new DspLine((uint)_program.Code.Count, (uint)loc.Line, (uint)(loc.Column + 1));
        var lines = _program.Lines;
        if (lines.Count > 0 && lines[^1].CodeOffset == line.CodeOffset) lines[^1] = line;
        else lines.Add(line);
    }

    // ---- scopes ----------------------------------------------------------------------

    private void Declare(Identifier id, int reg)
    {
        if (Taken(id.Name))
            throw new DspError(id, $"\"{id.Name}\" is already used.");
        _f.Scopes[^1][id.Name] = reg;
    }

    private int? Local(string name)
    {
        for (int i = _f.Scopes.Count - 1; i >= 0; i--)
            if (_f.Scopes[i].TryGetValue(name, out int r)) return r;
        return null;
    }

    private void Block(IEnumerable<Statement> body)
    {
        int mark = _f.Top;
        _f.Scopes.Add(new(StringComparer.Ordinal));
        foreach (var s in body) Statement(s);
        _f.Scopes.RemoveAt(_f.Scopes.Count - 1);
        DropRecords(_f.Scopes.Count);
        _f.Top = mark;
    }

    private void Body(Statement s)
    {
        if (s is BlockStatement b) Block(b.Body);
        else Block(new[] { s });
    }

    // ---- statements ------------------------------------------------------------------

    private void Statement(Statement s)
    {
        Mark(s);
        int mark = _f.Top;
        switch (s)
        {
            case ExpressionStatement { Expression: var e }:
                Effect(e);
                _f.Top = mark;
                break;
            case VariableDeclaration v:
                foreach (var d in v.Declarations) Local(d, v.Kind);
                break;
            case IfStatement i:
            {
                int cond = Expr(i.Test);
                int jz = Emit(DspOp.Jz, cond);
                _f.Top = mark;
                Body(i.Consequent);
                if (i.Alternate is null)
                {
                    Patch(jz, (uint)(_program.Code.Count - jz));
                    break;
                }
                int jmp = Emit(DspOp.Jmpf);
                Patch(jz, (uint)(_program.Code.Count - jz));
                Body(i.Alternate);
                Patch(jmp, (uint)(_program.Code.Count - jmp));
                break;
            }
            case ForStatement f:
                For(f);
                _f.Top = mark;
                break;
            case ReturnStatement r:
                ReturnValue(r.Argument, r);
                _f.Top = mark;
                break;
            case BlockStatement b:
                Block(b.Body);
                break;
            case EmptyStatement:
                break;
            case WhileStatement or DoWhileStatement or ForInStatement or ForOfStatement:
                throw new DspError(s, "This loop has no fixed bound.");
            case TryStatement: throw new DspError(s, "try is not available in a device.");
            case ThrowStatement: throw new DspError(s, "throw is not available in a device.");
            case BreakStatement: throw new DspError(s, "break is not available in a device.");
            case ContinueStatement: throw new DspError(s, "continue is not available in a device.");
            case SwitchStatement: throw new DspError(s, "switch is not available in a device; use if.");
            case FunctionDeclaration or ClassDeclaration:
                throw new DspError(s, s is ClassDeclaration ? "Objects cannot be created in a device."
                    : "Lists cannot be created while the device runs.");
            default:
                throw new DspError(s, $"{s.Type} is not available in a device.");
        }
    }

    private void Local(VariableDeclarator d, VariableDeclarationKind kind)
    {
        if (d.Id is ArrayPattern pattern)
        {
            if (d.Init is not CallExpression call) throw new DspError(d, "Lists cannot be created while the device runs.");
            int outs = Call(call, pattern.Elements.Count);
            var regs = new List<(Identifier, int)>();
            int i = 0;
            foreach (var el in pattern.Elements)
            {
                if (el is Identifier id) regs.Add((id, outs + i));
                else if (el is not null) throw new DspError(el, "Lists cannot be created while the device runs.");
                i++;
            }
            foreach (var (id, from) in regs)
            {
                // The outputs stay where the call put them: they become the locals.
                Declare(id, from);
            }
            return;
        }
        if (d.Id is not Identifier name) throw new DspError(d, "Objects cannot be created in a device.");
        if (_midi && LocalRecord(name, d.Init)) return;
        if (kind == VariableDeclarationKind.Var) kind = VariableDeclarationKind.Let;
        int reg = Temp();
        int mark = _f.Top;
        if (d.Init is null) Emit(DspOp.Ldc, reg, 0, 0, Const(0));
        else
        {
            int v = Expr(d.Init);
            if (v != reg) Emit(DspOp.Mov, reg, v);
        }
        _f.Top = mark;
        Declare(name, reg);
    }

    private void For(ForStatement f)
    {
        if (f.Init is not VariableDeclaration { Declarations.Count: 1 } decl || decl.Declarations[0] is not
            { Id: Identifier counter, Init: { } from })
            throw new DspError(f, "This loop has no fixed bound.");
        string name = counter.Name;
        double? start = TryConst(from, null, 0);
        double? end = f.Test switch
        {
            BinaryExpression { Operator: Operator.LessThan, Left: Identifier l, Right: var r } when l.Name == name => TryConst(r, null, 0),
            BinaryExpression { Operator: Operator.LessThanOrEqual, Left: Identifier l, Right: var r } when l.Name == name => TryConst(r, null, 0) + 1,
            _ => null,
        };
        bool step = f.Update switch
        {
            UpdateExpression { Operator: Operator.Increment, Argument: Identifier u } => u.Name == name,
            AssignmentExpression { Operator: Operator.AdditionAssignment, Left: Identifier u, Right: NumericLiteral { Value: 1 } } => u.Name == name,
            _ => false,
        };
        if (start is null || end is null || !step || start != Math.Floor(start.Value) || end != Math.Floor(end.Value))
            throw new DspError(f, "This loop has no fixed bound.");
        int count = (int)(end.Value - start.Value);
        if (count <= 0) return; // never runs
        if (count > MaxLoop) throw new DspError(f, "This loop has no fixed bound of 256 or fewer.");
        if (_f.LoopDepth + 1 > MaxLoopDepth) throw new DspError(f, "Loops are nested too deep (4 at most).");

        int index = Temp();
        int value = index;
        if (start != 0) value = Temp();
        _f.Scopes.Add(new(StringComparer.Ordinal) { [name] = value });
        _f.Counters.Add(value);
        int loop = Emit(DspOp.Loop, index);
        _f.LoopDepth++;
        if (start != 0) Emit(DspOp.Addc, value, index, 0, Const(start.Value));
        Body(f.Body);
        if (_program.Code.Count == loop + 1) Emit(DspOp.Nop);
        _f.LoopDepth--;
        _f.Counters.Remove(value);
        _f.Scopes.RemoveAt(_f.Scopes.Count - 1);
        int length = _program.Code.Count - loop - 1;
        if (length > 0xffff) throw new DspError(f, "This loop's body is too long.");
        Patch(loop, (uint)count | ((uint)length << 16));
    }

    private void ReturnValue(Expression? value, Node at)
    {
        if (_f.Inlines.Count > 0)
        {
            var inline = _f.Inlines[^1];
            if (_f.LoopDepth > inline.LoopDepth) throw new DspError(at, "return inside a loop is not available in a device.");
            if (value is not null)
            {
                int v = Expr(value);
                if (v != inline.Result) Emit(DspOp.Mov, inline.Result, v);
            }
            inline.Exits.Add(Emit(DspOp.Jmpf));
            return;
        }
        if (_f.Role is not (DspRole.Process or DspRole.VoiceProcess))
        {
            if (value is not null) throw new DspError(at, $"{RoleName(_f.Role)}() returns nothing.");
            Emit(DspOp.Ret);
            return;
        }
        if (value is null) throw new DspError(at, "process returns [l, r] or one number for both.");
        if (value is ArrayExpression arr)
        {
            if (arr.Elements.Count != 2 || arr.Elements.Any(e => e is not Expression or SpreadElement))
                throw new DspError(arr, "process returns [l, r] or one number for both.");
            int l = Expr((Expression)arr.Elements[0]!);
            int r = Expr((Expression)arr.Elements[1]!);
            Emit(DspOp.Stout, l, 0, 0, 0);
            Emit(DspOp.Stout, r, 0, 0, 1);
        }
        else
        {
            int v = Expr(value);
            Emit(DspOp.Stout, v, 0, 0, 0);
            Emit(DspOp.Stout, v, 0, 0, 1);
        }
        Emit(DspOp.Ret);
    }

    // ---- expressions with effects ----------------------------------------------------

    private void Effect(Expression e)
    {
        switch (e)
        {
            case AssignmentExpression a: Assign(a); break;
            case UpdateExpression u: Update(u); break;
            case CallExpression c: Call(c, 0); break;
            case ParenthesizedExpression p: Effect(p.Expression); break;
            default: Expr(e); break;
        }
    }

    private int Assign(AssignmentExpression a)
    {
        DspOp? op = a.Operator switch
        {
            Operator.Assignment => null,
            Operator.AdditionAssignment => DspOp.Add,
            Operator.SubtractionAssignment => DspOp.Sub,
            Operator.MultiplicationAssignment => DspOp.Mul,
            Operator.DivisionAssignment => DspOp.Div,
            Operator.RemainderAssignment => DspOp.Mod,
            Operator.ExponentiationAssignment => DspOp.Pow,
            _ => throw new DspError(a, "This kind of assignment is not available in a device."),
        };
        int value = Expr(a.Right);
        if (op is DspOp o)
        {
            int current = Read(a.Left);
            int t = Temp();
            Emit(o, t, current, value);
            value = t;
        }
        Store(a.Left, value);
        return value;
    }

    private int Update(UpdateExpression u)
    {
        int current = Read(u.Argument);
        int t = Temp();
        Emit(DspOp.Addc, t, current, 0, Const(u.Operator == Operator.Increment ? 1 : -1));
        Store(u.Argument, t);
        return t;
    }

    private int Read(Node target) => target is Expression e ? Expr(e)
        : throw new DspError(target, "Lists cannot be created while the device runs.");

    private void Store(Node target, int value)
    {
        switch (target)
        {
            case Identifier id when Record(id.Name) is { Kind: RecordKind.Voice }:
                throw new DspError(id, "The voice's note is read only.");
            case MemberExpression { Object: Identifier o } when Record(o.Name) is { Kind: RecordKind.Voice }:
                throw new DspError(target, "The voice's note is read only.");
            case Identifier id when Record(id.Name) is not null:
                throw new DspError(id, $"\"{id.Name}\" is a note and stays as it is; send a copy: send({{ ...{id.Name}, pitch: … }}).");
            case MemberExpression { Object: Identifier o } when Record(o.Name) is not null:
                throw new DspError(target, $"A note's parts are read only; send a copy: send({{ ...{o.Name}, pitch: … }}).");
            case Identifier id:
                if (Local(id.Name) is int reg)
                {
                    if (_f.Counters.Contains(reg)) throw new DspError(id, "A loop's counter cannot be changed inside it.");
                    if (reg != value) Emit(DspOp.Mov, reg, value);
                    return;
                }
                if (_state.TryGetValue(id.Name, out int slot))
                {
                    Emit(DspOp.Sts, value, 0, 0, (uint)slot);
                    return;
                }
                if (_voiceState.TryGetValue(id.Name, out int vslot))
                {
                    Emit(DspOp.Stv, value, 0, 0, (uint)VoiceSlot(id, vslot));
                    return;
                }
                if (_samples.ContainsKey(id.Name)) throw new DspError(id, $"\"{id.Name}\" is a sample: the user loads it on the device.");
                if (_params.ContainsKey(id.Name)) throw new DspError(id, $"\"{id.Name}\" is a parameter: the device reads it, the user sets it.");
                if (_consts.ContainsKey(id.Name) || _buffers.ContainsKey(id.Name))
                    throw new DspError(id, $"\"{id.Name}\" is a constant.");
                throw new DspError(id, $"Unknown name \"{id.Name}\".");
            case MemberExpression { Computed: true, Object: Identifier t, Property: Expression index }
                when _buffers.TryGetValue(t.Name, out var buf) && buf.Table:
            {
                int i = Expr(index);
                Emit(DspOp.Tset, value, i, 0, (uint)buf.Index);
                return;
            }
            case MemberExpression m:
                throw new DspError(m, "Objects cannot be created in a device.");
            default:
                throw new DspError(target, "Lists cannot be created while the device runs.");
        }
    }

    // ---- expressions -----------------------------------------------------------------

    private int Expr(Expression e)
    {
        if (TryConst(e, null, 0) is double k) return LoadConst(k);
        switch (e)
        {
            case Identifier id: return Name(id);
            case ParenthesizedExpression p: return Expr(p.Expression);
            case LogicalExpression l: return Logical(l);
            case BinaryExpression b: return Binary(b);
            case UpdateExpression u: return Update(u);
            case UnaryExpression u: return Unary(u);
            case ConditionalExpression c: return Conditional(c);
            case AssignmentExpression a: return Assign(a);
            case CallExpression c:
                return Call(c, 1);
            case MemberExpression m: return Member(m);
            case StringLiteral or TemplateLiteral or TaggedTemplateExpression:
                throw new DspError(e, "Text is only allowed in names and labels.");
            case ObjectExpression or NewExpression or ClassExpression:
                throw new DspError(e, "Objects cannot be created in a device.");
            case ArrayExpression or ArrowFunctionExpression or FunctionExpression or SpreadElement:
                throw new DspError(e, "Lists cannot be created while the device runs.");
            case ThisExpression: throw new DspError(e, "this is not available in a device.");
            case AwaitExpression: throw new DspError(e, "await is not available in a device.");
            case YieldExpression: throw new DspError(e, "yield is not available in a device.");
            case NullLiteral: throw new DspError(e, "null is not available in a device; use 0.");
            case SequenceExpression: throw new DspError(e, "Commas between values are not available in a device.");
            default: throw new DspError(e, $"{e.Type} is not available in a device.");
        }
    }

    private int Name(Identifier id)
    {
        string n = id.Name;
        if (Local(n) is int reg) return reg;
        if (Record(n) is Rec rec)
            throw new DspError(id, rec.Kind switch
            {
                RecordKind.Tick => $"\"{n}\" is the tick: use {n}.from and {n}.to (beats).",
                RecordKind.Voice => $"\"{n}\" is the voice's note: use its parts, {n}.pitch, {n}.hz, {n}.gate …",
                _ => $"\"{n}\" is a note: use its parts, {n}.pitch, {n}.velocity, {n}.at …",
            });
        if (_params.TryGetValue(n, out var p))
        {
            int r = Temp();
            Emit(DspOp.Ldp, r, 0, 0, p.Slot);
            if (_paramTables.TryGetValue(n, out int table))
            {
                int beats = Temp();
                Emit(DspOp.Tat, beats, r, 0, (uint)table);
                return beats;
            }
            return r;
        }
        if (_state.TryGetValue(n, out int slot))
        {
            int r = Temp();
            Emit(DspOp.Lds, r, 0, 0, (uint)slot);
            return r;
        }
        if (_voiceState.TryGetValue(n, out int vslot))
        {
            int r = Temp();
            Emit(DspOp.Ldv, r, 0, 0, (uint)VoiceSlot(id, vslot));
            return r;
        }
        if (_samples.ContainsKey(n)) throw new DspError(id, $"\"{n}\" is a sample: play it with {n}.play(speed).");
        if (_consts.TryGetValue(n, out var ce))
        {
            if (_f.Inlines.Any(i => i.Name == "const " + n)) throw new DspError(id, "Recursion is not allowed.");
            var marker = new Inline { Name = "const " + n, Result = -1, LoopDepth = int.MaxValue };
            _f.Inlines.Add(marker);
            try { return Expr(ce); }
            finally { _f.Inlines.Remove(marker); }
        }
        if (DspIntrinsics.Globals.TryGetValue(n, out var g))
        {
            int r = Temp();
            Emit(DspOp.Ldg, r, 0, 0, (uint)g);
            return r;
        }
        if (_buffers.ContainsKey(n)) throw new DspError(id, $"\"{n}\" is a buffer or table: read it with {n}.read(…) or {n}.at(…).");
        if (_functions.ContainsKey(n) || _lib.Find(n) is not null || DspIntrinsics.Builtins.ContainsKey(n))
            throw new DspError(id, "Lists cannot be created while the device runs.");
        throw new DspError(id, $"Unknown name \"{n}\".");
    }

    private int Binary(BinaryExpression b)
    {
        (DspOp op, bool swap) = b.Operator switch
        {
            Operator.Addition => (DspOp.Add, false),
            Operator.Subtraction => (DspOp.Sub, false),
            Operator.Multiplication => (DspOp.Mul, false),
            Operator.Division => (DspOp.Div, false),
            Operator.Remainder => (DspOp.Mod, false),
            Operator.Exponentiation => (DspOp.Pow, false),
            Operator.LessThan => (DspOp.Lt, false),
            Operator.LessThanOrEqual => (DspOp.Le, false),
            Operator.GreaterThan => (DspOp.Lt, true),
            Operator.GreaterThanOrEqual => (DspOp.Le, true),
            Operator.Equality or Operator.StrictEquality => (DspOp.Eq, false),
            Operator.Inequality or Operator.StrictInequality => (DspOp.Ne, false),
            _ => throw new DspError(b, "This operator is not available in a device."),
        };
        // x * k and x + k (either side for the commutative ones) fuse into one instruction.
        if (op is DspOp.Mul or DspOp.Add)
        {
            double? kr = TryConst(b.Right, null, 0), kl = TryConst(b.Left, null, 0);
            if (kr is double r1 || kl is double)
            {
                Expression other = kr is not null ? b.Left : b.Right;
                double k = kr ?? kl!.Value;
                int x = Expr(other);
                int d = Temp();
                Emit(op == DspOp.Mul ? DspOp.Mulc : DspOp.Addc, d, x, 0, Const(k));
                return d;
            }
        }
        if (op == DspOp.Sub && TryConst(b.Right, null, 0) is double sub)
        {
            int x = Expr(b.Left);
            int d = Temp();
            Emit(DspOp.Addc, d, x, 0, Const(-sub));
            return d;
        }
        int l = Expr(b.Left);
        int r = Expr(b.Right);
        int dest = Temp();
        Emit(op, dest, swap ? r : l, swap ? l : r);
        return dest;
    }

    private int Logical(LogicalExpression l)
    {
        DspOp op = l.Operator switch
        {
            Operator.LogicalAnd => DspOp.And,
            Operator.LogicalOr => DspOp.Or,
            _ => throw new DspError(l, "?? is not available in a device."),
        };
        int a = Expr(l.Left);
        int b = Expr(l.Right);
        int d = Temp();
        Emit(op, d, a, b);
        return d;
    }

    private int Unary(UnaryExpression u)
    {
        switch (u.Operator)
        {
            case Operator.UnaryPlus: return Expr(u.Argument);
            case Operator.UnaryNegation:
            {
                int x = Expr(u.Argument);
                int d = Temp();
                Emit(DspOp.Neg, d, x);
                return d;
            }
            case Operator.LogicalNot:
            {
                int x = Expr(u.Argument);
                int d = Temp();
                Emit(DspOp.Not, d, x);
                return d;
            }
            default:
                throw new DspError(u, $"{u.Operator.ToString().ToLowerInvariant()} is not available in a device.");
        }
    }

    private int Conditional(ConditionalExpression c)
    {
        // Both sides free of effects: compute both and select, no jump, so the process()
        // still runs a chunk at a time in the engine (research R22).
        if (Pure(c.Consequent) && Pure(c.Alternate))
        {
            int sel = Temp();
            int top = _f.Top;
            int t = Expr(c.Test);
            if (t != sel) Emit(DspOp.Mov, sel, t);
            _f.Top = top;
            int x = Expr(c.Consequent);
            int y = Expr(c.Alternate);
            Emit(DspOp.Sel, sel, x, y);
            _f.Top = top;
            return sel;
        }
        int dest = Temp();
        int mark = _f.Top;
        int cond = Expr(c.Test);
        int jz = Emit(DspOp.Jz, cond);
        _f.Top = mark;
        int a = Expr(c.Consequent);
        if (a != dest) Emit(DspOp.Mov, dest, a);
        _f.Top = mark;
        int jmp = Emit(DspOp.Jmpf);
        Patch(jz, (uint)(_program.Code.Count - jz));
        int b = Expr(c.Alternate);
        if (b != dest) Emit(DspOp.Mov, dest, b);
        _f.Top = mark;
        Patch(jmp, (uint)(_program.Code.Count - jmp));
        return dest;
    }

    private int Member(MemberExpression m)
    {
        if (RecordMember(m) is int field) return field;
        if (m is { Object: Identifier { Name: "Math" }, Computed: false, Property: Identifier p })
        {
            if (p.Name == "PI") return LoadConst(Math.PI);
            if (p.Name == "E") return LoadConst(Math.E);
        }
        if (m is { Computed: true, Object: Identifier t, Property: Expression index } && _buffers.TryGetValue(t.Name, out var buf) && buf.Table)
        {
            int i = Expr(index);
            int d = Temp();
            Emit(DspOp.Tat, d, i, 0, (uint)buf.Index);
            return d;
        }
        if (m is { Computed: false, Object: Identifier so, Property: Identifier sp } && _samples.TryGetValue(so.Name, out int sampleSlot))
            return SampleCall(m, sampleSlot, so.Name, sp.Name, null, 1);
        if (m is { Computed: false, Object: Identifier o } && _params.ContainsKey(o.Name))
            throw new DspError(m, $"\"{o.Name}\" is a number: it has no parts.");
        throw new DspError(m, "Objects cannot be created in a device.");
    }

    // ---- calls -----------------------------------------------------------------------

    /// <summary>Compile a call; returns the first output register (outputs follow it).</summary>
    // No assignment, no state-keeping call, no helper (which may assign): only values,
    // operators and one-instruction maths.
    private bool Pure(Node n)
    {
        switch (n)
        {
            case AssignmentExpression or UpdateExpression: return false;
            case CallExpression call:
                if (CalleeName(call.Callee) is not string name || _functions.ContainsKey(name)
                    || !DspIntrinsics.Builtins.ContainsKey(name))
                    return false;
                break;
        }
        foreach (var child in n.ChildNodes)
            if (child is not null && !Pure(child)) return false;
        return true;
    }

    private int Call(CallExpression call, int wanted)
    {
        if (call.Callee is MemberExpression { Computed: false, Object: Identifier so, Property: Identifier sm }
            && _samples.TryGetValue(so.Name, out int sampleSlot))
            return SampleCall(call, sampleSlot, so.Name, sm.Name, call.Arguments, wanted);
        if (call.Callee is MemberExpression { Computed: false, Object: Identifier obj, Property: Identifier method }
            && _buffers.TryGetValue(obj.Name, out var buf))
            return BufferCall(call, buf.Index, buf.Table, obj.Name, method.Name);

        string? name = CalleeName(call.Callee);
        if (name is null)
            throw new DspError(call.Callee, call.Callee is MemberExpression ? "Objects cannot be created in a device."
                : "Lists cannot be created while the device runs.");
        var args = call.Arguments;
        foreach (var a in args)
            if (a is SpreadElement) throw new DspError(a, "Lists cannot be created while the device runs.");

        if (_functions.TryGetValue(name, out var fn)) return InlineCall(call, name, fn);
        if (name == "send") return Send(call);
        if (name == "beats") return Beats(call);
        if (name is "noteOn" or "noteOff")
            throw new DspError(call, _midi ? $"{name}(…) makes a note: send it with send({name}(…))."
                : "Objects cannot be created in a device.");

        if (name == "smooth" && args.Count == 1 && args[0] is Identifier pid && _params.TryGetValue(pid.Name, out var param)
            && !_paramTables.ContainsKey(pid.Name))
        {
            param.Smoothed = true;
            int r = Temp();
            Emit(DspOp.Ldps, r, 0, 0, param.Slot);
            return r;
        }
        if (name == "ms" && args.Count == 1)
        {
            int x = Expr((Expression)args[0]);
            int s = Temp();
            Emit(DspOp.Ldg, s, 0, 0, (uint)DspGlobal.SampleRate);
            int d = Temp();
            Emit(DspOp.Mul, d, x, s);
            Emit(DspOp.Mulc, d, d, 0, Const(0.001));
            return d;
        }
        if (DspIntrinsics.Builtins.TryGetValue(name, out var bi))
        {
            if (args.Count != bi.Args) throw new DspError(call, $"{name} takes {bi.Args} value{(bi.Args == 1 ? "" : "s")}.");
            var regs = args.Select(a => Expr((Expression)a)).ToArray();
            int d = Temp();
            switch (bi.Op)
            {
                case DspOp.Clamp:
                    Emit(DspOp.Mov, d, regs[0]);
                    Emit(DspOp.Clamp, d, regs[1], regs[2]);
                    break;
                default:
                    Emit(bi.Op, d, regs[0], bi.Args > 1 ? regs[1] : 0);
                    break;
            }
            return d;
        }
        if (name == "mix" && args.Count == 3)
        {
            // a + (b - a) * t in two instructions.
            int a = Expr((Expression)args[0]);
            int b = Expr((Expression)args[1]);
            int t = Expr((Expression)args[2]);
            int diff = Temp();
            Emit(DspOp.Sub, diff, b, a);
            int d = Temp();
            Emit(DspOp.Mov, d, a);
            Emit(DspOp.Fma, d, diff, t);
            return d;
        }
        if (_lib.Find(name) is DspIntrinsic fnInfo) return Intrinsic(call, fnInfo, wanted);
        if (name is "buffer" or "table") throw new DspError(call, "Lists cannot be created while the device runs.");
        if (name is "eval" or "Function" or "require") throw new DspError(call.Callee, $"Unknown name \"{name}\".");
        throw new DspError(call.Callee, $"Unknown name \"{name}\".");
    }

    private int Intrinsic(CallExpression call, DspIntrinsic fn, int wanted)
    {
        var args = call.Arguments;
        if (args.Count < fn.Required || args.Count > fn.Args.Count)
            throw new DspError(call, fn.Required == fn.Args.Count
                ? $"{fn.Name} takes {fn.Args.Count} value{(fn.Args.Count == 1 ? "" : "s")}."
                : $"{fn.Name} takes {fn.Required} to {fn.Args.Count} values.");
        if (wanted > fn.Outputs || (wanted == 1 && fn.Outputs > 1))
            throw new DspError(call, fn.Outputs == 1 ? $"{fn.Name} gives one value."
                : $"{fn.Name} gives {fn.Outputs} values: take them with const [{string.Join(", ", Enumerable.Range(0, fn.Outputs).Select(i => (char)('a' + i)))}] = {fn.Name}(…).");
        var values = new int[fn.Args.Count];
        for (int i = 0; i < fn.Args.Count; i++)
            values[i] = i < args.Count ? Expr((Expression)args[i]) : LoadConst(fn.Args[i].Default ?? 0);
        return EmitIntrinsic(fn, values);
    }

    /// <summary>A call to an intrinsic whose argument values are in <paramref name="values"/>.</summary>
    private int EmitIntrinsic(DspIntrinsic fn, int[] values)
    {
        int inputs = _f.Top;
        for (int i = 0; i < fn.Args.Count; i++)
        {
            int r = Temp();
            if (values[i] != r) Emit(DspOp.Mov, r, values[i]);
        }
        int outputs = _f.Top;
        for (int i = 0; i < Math.Max(1, fn.Outputs); i++) Temp();
        uint site = (uint)_program.Sites.Count;
        _program.Sites.Add(new DspSite(fn.Id, _siteSlots, (uint)fn.State));
        _siteSlots += (uint)fn.State;
        Emit(DspOp.Call, fn.Args.Count > 0 ? inputs : 0, outputs, 0, site);
        return outputs;
    }

    /// <summary>A voice's own value, which only its entries can reach.</summary>
    private int VoiceSlot(Identifier id, int slot) => IsVoiceRole(_f.Role) ? slot
        : throw new DspError(id, $"\"{id.Name}\" belongs to each voice: use it in voice.noteOn, noteOff or process.");

    /// <summary>A sample slot's play, read, length or rate: its intrinsic with the slot first.</summary>
    private int SampleCall(Node at, int slot, string name, string method, IReadOnlyList<Node>? args, int wanted)
    {
        string? fnName = (method, args is null) switch
        {
            ("play", false) => wanted == 2 ? "samplePlay2" : "samplePlay",
            ("read", false) => "sampleRead",
            ("length", true) => "sampleLength",
            ("rate", true) => "sampleRate",
            _ => null,
        };
        if (fnName is null || _lib.Find(fnName) is not DspIntrinsic fn)
            throw new DspError(at, $"A sample plays with {name}.play(speed, loop) and reads with {name}.read(position, channel); "
                + $"{name}.length and {name}.rate are its frames and its own sample rate.");
        if (wanted > Math.Max(1, fn.Outputs))
            throw new DspError(at, $"{name}.{method} gives {(method == "play" ? "one value, or two: const [l, r] = " + name + ".play(…)" : "one value")}.");
        int given = args?.Count ?? 0;
        int max = fn.Args.Count - 1, required = Math.Max(0, fn.Required - 1);
        if (given < required || given > max)
            throw new DspError(at, method switch
            {
                "play" => $"{name}.play takes (speed, loop): speed 1 is its own pitch, loop 1 repeats it.",
                _ => $"{name}.read takes (position, channel): position in frames.",
            });
        if (args is not null)
            foreach (var a in args)
                if (a is SpreadElement) throw new DspError(a, "Lists cannot be created while the device runs.");
        if (!IsVoiceRole(_f.Role) && method == "play")
            throw new DspError(at, $"{name}.play belongs to the voice: call it in voice.process().");
        var values = new int[fn.Args.Count];
        values[0] = LoadConst(slot);
        for (int i = 1; i < fn.Args.Count; i++)
            values[i] = i - 1 < given ? Expr((Expression)args![i - 1]) : LoadConst(fn.Args[i].Default ?? 0);
        return EmitIntrinsic(fn, values);
    }

    private int BufferCall(CallExpression call, int index, bool table, string name, string method)
    {
        var args = call.Arguments;
        int Channel(int i) => i < args.Count ? (int)ConstOf(args[i]) : 0;
        byte channels = _program.Buffers[index].Channels;
        switch (table, method)
        {
            case (false, "read") when args.Count is 1 or 2:
            {
                int ch = Channel(1);
                if (ch < 0 || ch >= channels) throw new DspError(call, $"{name} has {channels} channel{(channels == 1 ? "" : "s")}.");
                int delay = Expr((Expression)args[0]);
                int d = Temp();
                Emit(DspOp.Bread, d, delay, ch, (uint)index);
                return d;
            }
            case (false, "write") when args.Count is 1 or 2:
            {
                int ch = Channel(1);
                if (ch < 0 || ch >= channels) throw new DspError(call, $"{name} has {channels} channel{(channels == 1 ? "" : "s")}.");
                int v = Expr((Expression)args[0]);
                Emit(DspOp.Bwrite, v, 0, ch, (uint)index);
                return v;
            }
            case (true, "at") when args.Count == 1:
            {
                int i = Expr((Expression)args[0]);
                int d = Temp();
                Emit(DspOp.Tat, d, i, 0, (uint)index);
                return d;
            }
            default:
                throw new DspError(call, table ? $"A table reads with {name}.at(i) or {name}[i] and writes with {name}[i] = x."
                    : $"A buffer reads with {name}.read(samples) and writes with {name}.write(x).");
        }
    }

    private int InlineCall(CallExpression call, string name, IFunction fn)
    {
        if (_f.Inlines.Any(i => i.Name == name)) throw new DspError(call, "Recursion is not allowed.");
        if (call.Arguments.Count > fn.Params.Count) throw new DspError(call, $"{name} takes {fn.Params.Count} values.");
        int result = Temp();
        Emit(DspOp.Ldc, result, 0, 0, Const(0));
        var args = new int[fn.Params.Count];
        for (int i = 0; i < fn.Params.Count; i++)
        {
            int r = Temp();
            int v = i < call.Arguments.Count ? Expr((Expression)call.Arguments[i]) : LoadConst(0);
            if (v != r) Emit(DspOp.Mov, r, v);
            args[i] = r;
        }
        var inline = new Inline { Name = name, Result = result, LoopDepth = _f.LoopDepth };
        _f.Inlines.Add(inline);
        int mark = _f.Top;
        var saved = _f.Scopes.ToList();
        // Note records too: a helper's own records end with it, so a second call can declare them again.
        var savedRecords = new Dictionary<string, Rec>(_f.Records, StringComparer.Ordinal);
        // A helper sees only its own values and the device's names, not the caller's locals:
        // its records too start empty but for a voice's note, so its own `n` can't clash.
        _f.Records.Clear();
        foreach (var (key, record) in savedRecords)
            if (record.Kind == RecordKind.Voice) _f.Records[key] = record;
        _f.Scopes.Clear();
        _f.Scopes.Add(new(StringComparer.Ordinal));
        for (int i = 0; i < fn.Params.Count; i++)
        {
            if (fn.Params[i] is not Identifier p) throw new DspError(fn.Params[i], "Lists cannot be created while the device runs.");
            _f.Scopes[0][p.Name] = args[i];
        }
        switch (fn.Body)
        {
            case FunctionBody body:
                foreach (var s in body.Body) Statement(s);
                break;
            case Expression e:
                int v = Expr(e);
                if (v != result) Emit(DspOp.Mov, result, v);
                break;
        }
        _f.Scopes.Clear();
        _f.Scopes.AddRange(saved);
        _f.Records.Clear();
        foreach (var (key, record) in savedRecords) _f.Records[key] = record;
        _f.Inlines.Remove(inline);
        foreach (int exit in inline.Exits) Patch(exit, (uint)(_program.Code.Count - exit));
        _f.Top = Math.Max(mark, result + 1);
        return result;
    }
}
