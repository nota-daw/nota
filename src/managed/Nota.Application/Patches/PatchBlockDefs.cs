// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a patch's boxes are (specs/127, contracts/patch-format.md): a box type's ports and how the
// editor shows it, for tool patches and device patches alike, and the catalogue a kind of patch
// draws its boxes from. Tool boxes come from the operation catalogue (Nota.Scripting's
// ToolBlocks), device boxes from the engine's intrinsics; the board sees only this.

using System.Text.Json.Nodes;
using Nota.Application.Assistant;
using Nota.Application.Localization;

namespace Nota.Application.Patches;

public enum PortKind { Event, Value }

/// <summary>What a value port holds; Any meets everything, Number and Int meet each other.</summary>
public enum ValueType { Any, Number, Int, Bool, Text, List }

public enum BlockFamily { Event, Operation, Logic, Value }

/// <summary>What a device patch's port carries: it decides the port's and its wire's colour.
/// None for a tool patch's ports.</summary>
public enum PortSignal { None, Audio, Control, Note, Trigger }

public sealed record PortDef(
    string Name,
    string Label,
    PortKind Kind,
    ValueType Type = ValueType.Any,
    JsonNode? Default = null,
    bool Required = false,
    bool InlineOnly = false,
    string? Description = null,
    IReadOnlyList<string>? Choices = null,
    string? Signal = null,    // a device patch port's kind, said in its tooltip: audio, control, note
    PortSignal Carries = PortSignal.None);

public sealed record BlockDef(
    string Type,
    string Title,
    string Group,
    BlockFamily Family,
    string Description,
    IReadOnlyList<PortDef> Inputs,
    IReadOnlyList<PortDef> Outputs,
    Safety Safety = Safety.Read,
    string? Tool = null,
    string? Event = null,
    bool Signals = false)   // a device patch's box: drawn with signal-coloured ports and wires
{
    public PortDef? Input(string name) => Inputs.FirstOrDefault(p => p.Name == name);
    public PortDef? Output(string name) => Outputs.FirstOrDefault(p => p.Name == name);
}

/// <summary>A problem a patch has: what, and the box or wire it is in.</summary>
public sealed record PatchError(string Message, string? Block = null, PatchWire? Wire = null)
{
    public override string ToString() => Block is { } b ? $"{b}: {Message}" : Wire is { } w ? $"{w.From} → {w.To}: {Message}" : Message;
}

public sealed record CompiledPatch(string Script, IReadOnlyList<PatchError> Errors, IReadOnlyList<string?> LineBlocks)
{
    public bool Ok => Errors.Count == 0;

    /// <summary>The box a script line (1-based) came from.</summary>
    public string? BlockAt(int? line) => line is { } l && l >= 1 && l <= LineBlocks.Count ? LineBlocks[l - 1] : null;
}

/// <summary>What a type of value is called in a port's tooltip and a wire's refusal.</summary>
public static class PatchWords
{
    public static string Of(ValueType t) => t switch
    {
        ValueType.Number => Loc.T("patch.type.number"),
        ValueType.Int => Loc.T("patch.type.int"),
        ValueType.Bool => Loc.T("patch.type.bool"),
        ValueType.Text => Loc.T("patch.type.text"),
        ValueType.List => Loc.T("patch.type.list"),
        _ => Loc.T("patch.type.any"),
    };
}

/// <summary>The boxes a kind of patch is made of, as the patch board asks for them.</summary>
public interface IPatchCatalog
{
    /// <summary>Every box type, in the order the box list shows them.</summary>
    IReadOnlyList<BlockDef> All { get; }

    /// <summary>A box's type and ports; a formula's or the Parameters box's ports are its own.
    /// Null for a type this catalogue does not have.</summary>
    BlockDef? Def(PatchDocument doc, PatchBlock block);

    /// <summary>Why a wire cannot join its ports; null when it can.</summary>
    string? CheckWire(PatchDocument doc, PatchWire wire);

    /// <summary>The patch as code (a tool's JavaScript, a device's DSP script) and its problems.</summary>
    CompiledPatch Compile(PatchDocument doc);
}
