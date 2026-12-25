// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// DspCompiler, MIDI events (specs/127 step 5, contracts/dsp-script.md § Event records). The
// note an entry handles is read field by field (`ldev`); a copy with changes — `{ ...n, pitch:
// n.pitch + 7 }` — and noteOn() / noteOff() build a record in six consecutive registers, which
// `send` takes. Records are read-only and never leave the entry; any other object is refused.

using Acornima;
using Acornima.Ast;

namespace Nota.Scripting.Dsp;

public sealed partial class DspCompiler
{
    private const int RecordFields = 6;

    private enum RecordKind { Incoming, Tick, Registers, Voice }

    private readonly record struct Rec(RecordKind Kind, int Base, int Depth);

    private static readonly Dictionary<string, DspEventField> NoteFields = new(StringComparer.Ordinal)
    {
        ["pitch"] = DspEventField.Pitch, ["velocity"] = DspEventField.Velocity, ["channel"] = DspEventField.Channel,
        ["at"] = DspEventField.At, ["id"] = DspEventField.Id,
    };

    private static readonly Dictionary<string, DspEventField> TickFields = new(StringComparer.Ordinal)
    {
        ["from"] = DspEventField.TickFrom, ["to"] = DspEventField.TickTo,
    };

    private static readonly Dictionary<string, DspNoteField> VoiceFields = new(StringComparer.Ordinal)
    {
        ["pitch"] = DspNoteField.Pitch, ["hz"] = DspNoteField.Hz, ["velocity"] = DspNoteField.Velocity,
        ["gate"] = DspNoteField.Gate, ["pressure"] = DspNoteField.Pressure, ["slide"] = DspNoteField.Slide,
    };

    private static bool IsEventRole(DspRole role) => role is DspRole.OnNote or DspRole.OnNoteOff or DspRole.OnTick;

    private static bool IsVoiceRole(DspRole role) => role is DspRole.VoiceOn or DspRole.VoiceOff or DspRole.VoiceProcess;

    private Rec? Record(string name) => _f.Records.TryGetValue(name, out var r) ? r : null;

    /// <summary>An event entry's parameter: the note (onNote, onNoteOff) or the tick (onTick).</summary>
    private void BindEventParam(DspRole role, IFunction fn)
    {
        if (fn.Params.Count > 1)
            throw new DspError(fn.Params[1], role == DspRole.OnTick ? "onTick takes (t)." : $"{RoleName(role)} takes (n).");
        if (fn.Params.Count == 0) return;
        if (fn.Params[0] is not Identifier p) throw new DspError(fn.Params[0], "Lists cannot be created while the device runs.");
        if (Taken(p.Name)) throw new DspError(p, $"\"{p.Name}\" is already used.");
        _f.Records[p.Name] = new Rec(role == DspRole.OnTick ? RecordKind.Tick : RecordKind.Incoming, -1, 0);
    }

    /// <summary>A field of a record (n.pitch, t.from), or null when the object is not a record.</summary>
    private int? RecordMember(MemberExpression m)
    {
        if (m is not { Object: Identifier o } || Record(o.Name) is not Rec rec) return null;
        if (m.Computed || m.Property is not Identifier field)
            throw new DspError(m, $"\"{o.Name}\" has named parts: {o.Name}.pitch, {o.Name}.velocity …");
        if (rec.Kind == RecordKind.Voice)
        {
            if (!VoiceFields.TryGetValue(field.Name, out var vf))
                throw new DspError(m.Property, $"A voice's note has pitch, hz, velocity, gate, pressure and slide, not \"{field.Name}\".");
            int vr = Temp();
            Emit(DspOp.Ldev, vr, 0, 0, (uint)vf);
            return vr;
        }
        var fields = rec.Kind == RecordKind.Tick ? TickFields : NoteFields;
        if (!fields.TryGetValue(field.Name, out var f))
            throw new DspError(m.Property, rec.Kind == RecordKind.Tick
                ? $"A tick has from and to (in beats), not \"{field.Name}\"."
                : $"A note has pitch, velocity, channel, at and id, not \"{field.Name}\".");
        if (rec.Kind == RecordKind.Registers) return rec.Base + (int)f;
        int r = Temp();
        Emit(DspOp.Ldev, r, 0, 0, (uint)f);
        return r;
    }

    /// <summary>Build a record into fresh registers: a copy with changes, noteOn() or noteOff().</summary>
    private int RecordValue(Expression e)
    {
        if (_instrument) throw new DspError(e, "Objects cannot be created in a device.");
        if (!_midi || !IsEventRole(_f.Role))
            throw new DspError(e, _midi ? "Notes are made and sent in onNote, onNoteOff and onTick."
                : "Objects cannot be created in a device.");
        switch (e)
        {
            case Identifier id when Record(id.Name) is Rec rec:
            {
                if (rec.Kind == RecordKind.Registers) return rec.Base;
                if (rec.Kind == RecordKind.Tick) throw new DspError(id, "A tick is not a note: send noteOn(pitch, velocity, at).");
                int b = Block6();
                for (int i = 0; i < RecordFields; i++) Emit(DspOp.Ldev, b + i, 0, 0, (uint)i);
                return b;
            }
            case ObjectExpression obj: return Copy(obj);
            case CallExpression { Callee: Identifier { Name: "noteOn" or "noteOff" } c } call: return Make(call, c.Name == "noteOn");
            case ParenthesizedExpression p: return RecordValue(p.Expression);
            case MemberExpression m when RecordMember(m) is not null: // an unknown part says so first
                throw new DspError(e, "send takes a note: the one this call handles, a copy { ...n, pitch: … }, or noteOn(…) / noteOff(…).");
            default:
                throw new DspError(e, "send takes a note: the one this call handles, a copy { ...n, pitch: … }, or noteOn(…) / noteOff(…).");
        }
    }

    private int Block6()
    {
        int b = Temp();
        for (int i = 1; i < RecordFields; i++) Temp();
        return b;
    }

    private void Put(int dest, Expression value)
    {
        int mark = _f.Top;
        int v = Expr(value);
        if (v != dest) Emit(DspOp.Mov, dest, v);
        _f.Top = mark;
    }

    private int Copy(ObjectExpression obj)
    {
        if (obj.Properties.Count == 0 || obj.Properties[0] is not SpreadElement { Argument: Identifier src }
            || Record(src.Name) is not Rec from || from.Kind == RecordKind.Tick)
            throw new DspError(obj, "Objects cannot be created in a device.");
        int b = RecordValue(src);
        if (from.Kind == RecordKind.Registers)
        {
            // A copy of a copy: new registers, so the first stays as it was.
            int fresh = Block6();
            for (int i = 0; i < RecordFields; i++) Emit(DspOp.Mov, fresh + i, b + i);
            b = fresh;
        }
        foreach (var p in obj.Properties.Skip(1))
        {
            if (p is not Property { Computed: false } prop || KeyName(prop.Key) is not string key)
                throw new DspError(p, "A note copy changes named parts: { ...n, pitch: n.pitch + 7 }.");
            if (key is "channel" or "id") throw new DspError(prop.Key, $"A note's {key} is read only.");
            if (!NoteFields.TryGetValue(key, out var f))
                throw new DspError(prop.Key, $"A note has pitch, velocity, channel, at and id, not \"{key}\".");
            Put(b + (int)f, (Expression)prop.Value);
        }
        return b;
    }

    private int Make(CallExpression call, bool on)
    {
        var args = call.Arguments;
        int max = on ? 3 : 2;
        if (args.Count < 1 || args.Count > max || args.Any(a => a is SpreadElement))
            throw new DspError(call, on ? "noteOn takes (pitch, velocity, at): velocity 0–1, at in samples (0 now)."
                : "noteOff takes (pitch, at): at in samples (0 now).");
        int b = Block6();
        Emit(DspOp.Ldc, b + (int)DspEventField.On, 0, 0, Const(on ? 1 : 0));
        Put(b + (int)DspEventField.Pitch, (Expression)args[0]);
        if (on && args.Count > 1) Put(b + (int)DspEventField.Velocity, (Expression)args[1]);
        else Emit(DspOp.Ldc, b + (int)DspEventField.Velocity, 0, 0, Const(on ? 1 : 0));
        Emit(DspOp.Ldc, b + (int)DspEventField.Channel, 0, 0, Const(1));
        int at = on ? 2 : 1;
        if (args.Count > at) Put(b + (int)DspEventField.At, (Expression)args[at]);
        else Emit(DspOp.Ldc, b + (int)DspEventField.At, 0, 0, Const(0));
        Emit(DspOp.Ldc, b + (int)DspEventField.Id, 0, 0, Const(0));
        return b;
    }

    /// <summary>send(note): the record's six registers to the engine.</summary>
    private int Send(CallExpression call)
    {
        if (!_midi) throw new DspError(call.Callee, "send() is only available in a MIDI effect.");
        if (call.Arguments.Count != 1 || call.Arguments[0] is not Expression e)
            throw new DspError(call, "send takes one note.");
        int b = RecordValue(e);
        Emit(DspOp.Send, b);
        return b;
    }

    /// <summary>A local holding a note copy: <c>const m = { ...n, pitch: 60 }</c>.</summary>
    private bool LocalRecord(Identifier name, Expression? init)
    {
        bool isRecord = init is ObjectExpression || init is CallExpression { Callee: Identifier { Name: "noteOn" or "noteOff" } }
            || (init is Identifier i && Record(i.Name) is not null);
        if (!isRecord) return false;
        if (Taken(name.Name) || Local(name.Name) is not null || Record(name.Name) is not null)
            throw new DspError(name, $"\"{name.Name}\" is already used.");
        int b = RecordValue(init!);
        _f.Records[name.Name] = new Rec(RecordKind.Registers, b, _f.Scopes.Count);
        return true;
    }

    /// <summary>beats(b): b beats in samples at the current tempo (60 · sr / bpm per beat).</summary>
    private int Beats(CallExpression call)
    {
        if (call.Arguments.Count != 1 || call.Arguments[0] is not Expression e) throw new DspError(call, "beats takes one value.");
        int x = Expr(e);
        int sr = Temp();
        Emit(DspOp.Ldg, sr, 0, 0, (uint)DspGlobal.SampleRate);
        int bpm = Temp();
        Emit(DspOp.Ldg, bpm, 0, 0, (uint)DspGlobal.Bpm);
        int d = Temp();
        Emit(DspOp.Mul, d, x, sr);
        Emit(DspOp.Mulc, d, d, 0, Const(60));
        Emit(DspOp.Div, d, d, bpm);
        return d;
    }

    private void DropRecords(int depth)
    {
        foreach (var key in _f.Records.Where(r => r.Value.Kind == RecordKind.Registers && r.Value.Depth > depth)
            .Select(r => r.Key).ToList())
            _f.Records.Remove(key);
    }
}
