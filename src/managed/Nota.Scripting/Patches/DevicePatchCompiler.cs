// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// DevicePatchCompiler (specs/127 T127, contracts/patch-format.md, research R12): a device patch
// is lowered to the DSP script it stands for, and that script is compiled like any other, so a
// patch and its code can never play differently and "Show as code" is the lowered text. The
// checks a patch needs before that (unknown boxes and ports, types, an input with two wires, a
// loop with no delay in it, the limits) name the box or the wire; the compiler's own errors are
// mapped back to the box their line came from, a formula's to its own line and column.

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Scripting.Dsp;

using Nota.Application.Patches;

namespace Nota.Scripting.Patches;

/// <summary>Where a line of the lowered script came from: a box, and for a formula or script box
/// its own line, with the renames on it (original column, original length, new length).</summary>
public sealed record DevicePatchLine(string Block, int SourceLine, IReadOnlyList<(int Column, int From, int To)> Edits);

public sealed record CompiledDevicePatch(string Script, IReadOnlyList<DspDiagnostic> Errors, IReadOnlyList<DevicePatchLine?> Lines)
{
    public bool Ok => Errors.Count == 0;

    /// <summary>A compiler error on the lowered script, told against the box it came from.</summary>
    public DspDiagnostic Map(DspDiagnostic d)
    {
        if (d.Line < 1 || d.Line > Lines.Count || Lines[d.Line - 1] is not { } at) return d;
        if (at.SourceLine < 1) return new DspDiagnostic(0, 0, d.Message) { Block = at.Block };
        int col = d.Column - 1, shift = 0;
        foreach (var (column, from, to) in at.Edits)
        {
            int start = column + shift;
            if (col < start) break;
            if (col < start + to) return new DspDiagnostic(at.SourceLine, column + 1, d.Message) { Block = at.Block };
            shift += to - from;
        }
        return new DspDiagnostic(at.SourceLine, col - shift + 1, d.Message) { Block = at.Block };
    }
}

public static partial class DevicePatchCompiler
{
    /// <summary>The device kind a patch's JSON declares: 0 audio effect, 1 MIDI effect, 2 instrument.</summary>
    public static int KindOf(string json) => PatchDocument.Parse(json).Doc?.Kind switch
    {
        "midiEffect" => 1,
        "instrument" => 2,
        _ => 0,
    };

    public static string PatchKindOf(int kind) => CustomDeviceKinds.PatchKind(kind);

    /// <summary>Check, lower and compile a device patch. Never throws.</summary>
    public static DspCompileResult Compile(string json, DspIntrinsics lib, IReadOnlyList<uint> slotIds)
    {
        var (doc, error) = PatchDocument.Parse(json);
        if (doc is null) return new DspCompileResult { Errors = [new DspDiagnostic(1, 1, error ?? "Not a patch.")] };
        CompiledDevicePatch lowered;
        try { lowered = Lower(doc, lib); }
        catch (Exception e) when (e is InvalidCastException or InvalidOperationException or FormatException or ArgumentException)
        {
            // A value of the wrong kind somewhere inside a box: say so instead of failing.
            return new DspCompileResult { Errors = [new DspDiagnostic(1, 1, "The patch has a value of the wrong kind: " + e.Message)] };
        }
        if (!lowered.Ok) return new DspCompileResult { Errors = lowered.Errors };
        var result = DspCompiler.Compile(lowered.Script, lib, slotIds);
        if (result.Ok) return result;
        return new DspCompileResult { Errors = result.Errors.Select(lowered.Map).ToList() };
    }

    /// <summary>Lower a device patch to its DSP script, with every check that names a box or wire.</summary>
    public static CompiledDevicePatch Lower(PatchDocument doc, DspIntrinsics lib)
    {
        if (!DeviceBlocks.ScriptKinds.ContainsKey(doc.Kind))
            return new CompiledDevicePatch("", [new DspDiagnostic(1, 1, $"\"{doc.Kind}\" is not a device patch: its kind is audioEffect, midiEffect or instrument.")], []);
        var lowering = new Lowering(doc, new DeviceBlocks(doc.Kind, lib));
        lowering.Run();
        return new CompiledDevicePatch(lowering.Text(), lowering.Errors, lowering.Map);
    }

    /// <summary>Why a wire cannot be drawn (null when it can): for the editor, as the user drags.</summary>
    public static string? CheckWire(PatchDocument doc, DeviceBlocks blocks, PatchWire w)
    {
        var from = doc.Block(w.FromBlock);
        var to = doc.Block(w.ToBlock);
        if (from is null || to is null) return "A wire joins two boxes.";
        if (PortsOf(doc, blocks, from).Outputs.FirstOrDefault(p => p.Name == w.FromPort) is not { } a) return $"{from.Id} has no output \"{w.FromPort}\".";
        if (PortsOf(doc, blocks, to).Inputs.FirstOrDefault(p => p.Name == w.ToPort) is not { } b) return $"{to.Id} has no input \"{w.ToPort}\".";
        // A formula takes audio too: it then runs on each channel, and its outputs are audio
        // (as the lowering reads them), so what they may go into is checked as audio.
        var kind = from.Type == "formula" && AudioFormulas(doc, blocks).Contains(from.Id) ? DevicePort.Audio : a.Kind;
        if (!DeviceBlocks.Joins(kind, b.Kind) && !(to.Type == "formula" && kind == DevicePort.Audio))
            return $"{kind} cannot go into {b.Kind}.";
        if (doc.Wires.Any(x => x.To == w.To && x != w)) return "This input already has a wire.";
        return null;
    }

    /// <summary>The formulas audio is wired into, directly or through other formulas: their ports
    /// are audio (the same rule the lowering applies).</summary>
    public static HashSet<string> AudioFormulas(PatchDocument doc, DeviceBlocks blocks)
    {
        var audio = new HashSet<string>(StringComparer.Ordinal);
        // The boxes and wires are read once: each read of the document builds them anew.
        // A repeated id keeps its first box, as doc.Block finds it (the compiler reports the repeat).
        var byId = new Dictionary<string, PatchBlock>(StringComparer.Ordinal);
        foreach (var b in doc.Blocks) byId.TryAdd(b.Id, b);
        var wires = doc.Wires.Where(w => byId.TryGetValue(w.ToBlock, out var to) && to.Type == "formula" && byId.ContainsKey(w.FromBlock)).ToList();
        var fromAudio = wires.Where(w => byId[w.FromBlock].Type != "formula"
            && PortsOf(doc, blocks, byId[w.FromBlock]).Outputs.FirstOrDefault(p => p.Name == w.FromPort)?.Kind == DevicePort.Audio).ToHashSet();
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var w in wires)
                if (!audio.Contains(w.ToBlock) && (fromAudio.Contains(w) || byId[w.FromBlock].Type == "formula" && audio.Contains(w.FromBlock)))
                    changed |= audio.Add(w.ToBlock);
        }
        return audio;
    }

    /// <summary>A box's ports: the catalogue's, a formula's own inlets and outlets, the parameters.</summary>
    public static DeviceBlockDef PortsOf(PatchDocument doc, DeviceBlocks blocks, PatchBlock b)
    {
        var def = blocks.Find(b.Type);
        return b.Type switch
        {
            "formula" => def! with
            {
                Inputs = b.Inputs.Select(n => new DevicePortDef(n, DevicePort.Control)).ToList(),
                Outputs = b.Outputs.Select(n => new DevicePortDef(n, DevicePort.Control)).ToList(),
            },
            "param.out" => def! with
            {
                Outputs = ParamIds(doc, b).Select(n => new DevicePortDef(n, DevicePort.Control)).ToList(),
            },
            _ => def ?? new DeviceBlockDef(b.Type, b.Type, "", "", [], []),
        };
    }

    private static IReadOnlyList<string> ParamIds(PatchDocument doc, PatchBlock b)
    {
        var all = doc.Params.Select(p => p.Id).ToList();
        if (b.Params["ids"] is not JsonArray ids) return all;
        return ids.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "").Where(all.Contains).ToList();
    }

    /// <summary>A code-written device drawn as a patch: one script box (FR-039).</summary>
    public static PatchDocument FromScript(string source, int kind, string name)
    {
        var doc = new PatchDocument(PatchKindOf(kind), name);
        var box = doc.AddBlock("script", 40, 40);
        doc.SetSource(box.Id, source);
        return doc;
    }

    /// <summary>The source of a patch that is one script box, or null.</summary>
    public static string? ScriptOf(PatchDocument doc) =>
        doc.Blocks is [{ Type: "script" } only] ? only.Source : null;

    internal static string Num(double v) =>
        double.IsFinite(v) ? v.ToString("R", CultureInfo.InvariantCulture) : "0";

    internal static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
            sb.Append(c switch { '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "", _ => c.ToString() });
        return sb.Append('"').ToString();
    }

    internal static bool IsIdentifier(string s) =>
        s.Length > 0 && (char.IsLetter(s[0]) || s[0] == '_') && s.All(c => char.IsLetterOrDigit(c) || c == '_');
}
