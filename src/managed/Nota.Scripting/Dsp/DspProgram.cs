// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A compiled device program before it is written out (specs/127 contracts/device-program.md):
// the opcodes, sections and the writer. The numbers mirror the engine's
// modules/customdevice/src/program/Format.h; append only.

using System.Security.Cryptography;
using System.Text;

namespace Nota.Scripting.Dsp;

public enum DspOp : byte
{
    Nop = 0, Mov = 1, Ldc = 2, Ldp = 3, Ldps = 4, Lds = 5, Sts = 6, Ldin = 7, Stout = 8, Ldg = 9,
    Add = 10, Sub = 11, Mul = 12, Div = 13, Mod = 14, Neg = 15, Abs = 16, Min = 17, Max = 18, Fma = 19,
    Lt = 20, Le = 21, Eq = 22, Ne = 23, Sel = 24, And = 25, Or = 26, Not = 27,
    Sin = 28, Cos = 29, Tan = 30, Tanh = 31, Exp = 32, Log = 33, Pow = 34, Sqrt = 35,
    Floor = 36, Ceil = 37, Round = 38, Clamp = 39, Wrap = 40, Fold = 41,
    Jmpf = 42, Jz = 43, Loop = 44, Ret = 45, Call = 46,
    Bread = 47, Bwrite = 48, Tat = 49, Tset = 50, Send = 51, Ldev = 52, Stev = 53,
    Mulc = 54, Addc = 55, Stoutm = 56, Ldv = 57, Stv = 58,
}

public enum DspGlobal : uint { SampleRate = 0, Bpm = 1, Beat = 2, Playing = 3, BlockSize = 4 }

public enum DspRole : byte
{
    Init = 0, Block = 1, Process = 2, OnNote = 3, OnNoteOff = 4, OnCc = 5, OnTick = 6,
    VoiceOn = 7, VoiceOff = 8, VoiceProcess = 9,
}

/// <summary>The voice's note an instrument's voice entries read (Format.h NoteField).</summary>
public enum DspNoteField : uint { Pitch = 0, Hz = 1, Velocity = 2, Gate = 3, Pressure = 4, Slide = 5 }

/// <summary>An event record's fields (Format.h EventField): `ldev` reads them, `send` takes the
/// first <see cref="RecordFields"/> from consecutive registers.</summary>
public enum DspEventField : uint { On = 0, Pitch = 1, Velocity = 2, Channel = 3, At = 4, Id = 5, TickFrom = 6, TickTo = 7 }

public enum DspCurve : byte { Linear = 0, Exponential = 1, Stepped = 2, Toggle = 3 }

public readonly record struct DspInstr(DspOp Op, byte A, byte B, byte C, uint Imm);

public sealed record DspParam(string Name, uint Id, byte Slot, double Min, double Max, double Default,
    DspCurve Curve, string Unit, IReadOnlyList<string> Choices, string Helper)
{
    public bool Smoothed { get; set; }
    public string Description { get; set; } = "";
    /// <summary>The stable id of a parameter: FNV-1a of its name, so values follow the name.</summary>
    public static uint IdOf(string name)
    {
        uint h = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(name)) { h ^= b; h *= 16777619; }
        return h;
    }
}

public sealed record DspBuffer(byte Type, byte Channels, double Size, float[] Init);

public sealed record DspSite(ushort Intrinsic, uint StateOffset, uint StateSize);

public sealed record DspEntry(DspRole Role, ushort Registers, uint CodeOffset, uint Length);

public readonly record struct DspLine(uint CodeOffset, uint Line, uint Column);

/// <summary>A compiled program: everything the engine's loader reads.</summary>
public sealed class DspProgram
{
    public byte Kind { get; set; }
    /// <summary>An instrument's voice count (1–64); 0 for effects.</summary>
    public byte Voices { get; set; }
    public uint Latency { get; set; }

    /// <summary>The device's card layout as JSON, or empty.</summary>
    public string Card { get; set; } = "";
    public string Name { get; set; } = "";
    // The slot index is the automation address. Keep retired IDs so their lanes stay dormant.
    internal List<uint> SlotIds { get; } = new();
    public List<DspParam> Params { get; } = new();
    public List<double> Constants { get; } = new();
    public List<double> State { get; } = new();
    public List<string> StateNames { get; } = new();
    /// <summary>An instrument's per-voice state: initial values and names.</summary>
    public List<double> VoiceState { get; } = new();
    public List<string> VoiceStateNames { get; } = new();
    /// <summary>An instrument's sample slots by name, in slot order (nota_engine_custom_buffer_set).</summary>
    public List<string> SampleNames { get; } = new();
    public List<DspBuffer> Buffers { get; } = new();
    public List<DspSite> Sites { get; } = new();
    public List<DspEntry> Entries { get; } = new();
    public List<DspInstr> Code { get; } = new();
    public List<DspLine> Lines { get; } = new();

    public const uint CompilerVersion = 1;

    /// <summary>The line of the source an instruction came from (0 when unknown).</summary>
    public int LineAt(int codeOffset)
    {
        int line = 0;
        foreach (var l in Lines)
        {
            if (l.CodeOffset > codeOffset) break;
            line = (int)l.Line;
        }
        return line;
    }

    /// <summary>The program bytes, ending with META: a SHA-256 of everything before it.</summary>
    public byte[] ToBytes()
    {
        var w = new Writer();
        w.Bytes("NCDP"u8);
        w.U16(1); w.U8(Kind); w.U8(0); w.U8(Voices); w.U32(Latency);
        bool retired = SlotIds.Count > Params.Count, named = Name.Length > 0 && Name != "Custom";
        w.U16((ushort)((retired ? 10 : 9) + (Card.Length > 0 ? 1 : 0) + (named ? 1 : 0)));

        w.Section("PARM", s =>
        {
            s.U16((ushort)Params.Count);
            foreach (var p in Params)
            {
                s.U32(p.Id); s.U8(p.Slot); s.U8((byte)p.Curve); s.U8(p.Smoothed ? (byte)1 : (byte)0);
                s.F64(p.Min); s.F64(p.Max); s.F64(p.Default); s.F32(20f);
                s.Text(p.Name); s.Text(p.Unit);
                s.U8((byte)Math.Min(255, p.Choices.Count));
                foreach (var c in p.Choices.Take(255)) s.Text(c);
            }
        });
        w.Section("CNST", s => { s.U32((uint)Constants.Count); foreach (var c in Constants) s.F64(c); });
        w.Section("STAT", s =>
        {
            s.U32((uint)State.Count); s.U32((uint)VoiceState.Count);
            foreach (var v in State) s.F64(v);
            foreach (var v in VoiceState) s.F64(v);
        });
        w.Section("BUFF", s =>
        {
            s.U16((ushort)Buffers.Count);
            foreach (var b in Buffers)
            {
                s.U8(b.Type); s.U8(b.Channels); s.F64(b.Size);
                s.U32((uint)b.Init.Length);
                foreach (var v in b.Init) s.F32(v);
            }
        });
        w.Section("INTR", s =>
        {
            s.U16((ushort)Sites.Count);
            foreach (var site in Sites) { s.U16(site.Intrinsic); s.U32(site.StateOffset); s.U32(site.StateSize); }
        });
        w.Section("ENTR", s =>
        {
            s.U8((byte)Entries.Count);
            foreach (var e in Entries) { s.U8((byte)e.Role); s.U16(e.Registers); s.U32(e.CodeOffset); s.U32(e.Length); s.U32(0); }
        });
        w.Section("CODE", s =>
        {
            s.U32((uint)Code.Count);
            foreach (var i in Code) { s.U8((byte)i.Op); s.U8(i.A); s.U8(i.B); s.U8(i.C); s.U32(i.Imm); }
        });
        w.Section("LINE", s =>
        {
            s.U32((uint)Lines.Count);
            foreach (var l in Lines) { s.U32(l.CodeOffset); s.U32(l.Line); s.U32(l.Column); }
        });
        // Distinguish otherwise identical programs with different reserved automation lanes.
        if (retired) w.Section("SLOT", s => { foreach (uint id in SlotIds) s.U32(id); });
        // The card layout: the engine skips this section, but it is in the fingerprint, so two
        // layouts of one program are two devices' sources and each edit is its own undo step.
        if (Card.Length > 0) w.Section("CARD", s => { byte[] utf8 = Encoding.UTF8.GetBytes(Card); s.U32((uint)utf8.Length); s.Bytes(utf8); });
        // The device's name: skipped by the engine like CARD, but in the fingerprint, so a renamed
        // device (Save as) is its own source and undo or another device never takes the new name.
        if (named) w.Section("NAME", s => { byte[] utf8 = Encoding.UTF8.GetBytes(Name); s.U32((uint)utf8.Length); s.Bytes(utf8); });
        byte[] hash = SHA256.HashData(w.ToArray());
        w.Section("META", s => { s.Bytes(hash); s.U32(CompilerVersion); });
        return w.ToArray();
    }

    /// <summary>The fingerprint the engine reports for these bytes (the META hash), as hex.</summary>
    public static string FingerprintOf(byte[] bytes) =>
        bytes.Length >= 40 ? Convert.ToHexStringLower(bytes.AsSpan(bytes.Length - 36, 32)) : "";

    private sealed class Writer
    {
        private readonly MemoryStream _out = new();
        public void U8(byte v) => _out.WriteByte(v);
        public void U16(ushort v) { Span<byte> b = stackalloc byte[2]; BitConverter.TryWriteBytes(b, v); _out.Write(b); }
        public void U32(uint v) { Span<byte> b = stackalloc byte[4]; BitConverter.TryWriteBytes(b, v); _out.Write(b); }
        public void F32(float v) { Span<byte> b = stackalloc byte[4]; BitConverter.TryWriteBytes(b, v); _out.Write(b); }
        public void F64(double v) { Span<byte> b = stackalloc byte[8]; BitConverter.TryWriteBytes(b, v); _out.Write(b); }
        public void Bytes(ReadOnlySpan<byte> b) => _out.Write(b);
        public void Text(string s)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(s);
            int n = Math.Min(255, utf8.Length);
            U8((byte)n);
            _out.Write(utf8, 0, n);
        }
        public void Section(string tag, Action<Writer> body)
        {
            var s = new Writer();
            body(s);
            byte[] payload = s.ToArray();
            Bytes(Encoding.ASCII.GetBytes(tag));
            U32((uint)payload.Length);
            Bytes(payload);
        }
        public byte[] ToArray() => _out.ToArray();
    }
}
