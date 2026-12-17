// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A custom device's name, read from and written into its source (specs/127 T137): a patch's
// meta.name, a script's device({ name: "…" }). Save as renames a device through here, so the
// card, the browser and the saved file all show the name the source carries.

using Acornima;
using Acornima.Ast;
using Nota.Application.Patches;
using Nota.Scripting.Patches;

namespace Nota.Scripting.Devices;

public static class DeviceNames
{
    public const int MaxLength = 64;

    /// <summary>The name a device's source gives it; empty when it gives none.</summary>
    public static string Of(string source)
    {
        if (PatchDocument.Looks(source)) return PatchDocument.Parse(source).Doc?.Name ?? "";
        return Device(source) is { } device && NameProperty(device) is { Value: StringLiteral s } ? s.Value : "";
    }

    /// <summary>The source with its device named <paramref name="name"/>: the patch's name, or
    /// the script's name: property (added after the object's brace when it has none). The
    /// source comes back unchanged when it cannot be read.</summary>
    public static string With(string source, string name)
    {
        name = Clean(name);
        if (PatchDocument.Looks(source))
        {
            if (PatchDocument.Parse(source).Doc is not { } doc) return source;
            doc.Name = name;
            return doc.ToJson();
        }
        if (Device(source) is not { } device) return source;
        string literal = DevicePatchCompiler.Quote(name);
        if (NameProperty(device) is { } p)
            return source[..p.Value.Range.Start] + literal + source[p.Value.Range.End..];
        int brace = device.Range.Start + 1;
        return source[..brace] + " name: " + literal + "," + source[brace..];
    }

    /// <summary>A name as the library keeps it: trimmed, one line, at most 64 characters.</summary>
    public static string Clean(string name)
    {
        name = string.Join(' ', name.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return name.Length > MaxLength ? name[..MaxLength].TrimEnd() : name;
    }

    private static ObjectExpression? Device(string source)
    {
        Module module;
        try { module = new Parser(new ParserOptions { Tolerant = true }).ParseModule(source); }
        catch (ParseErrorException) { return null; }
        foreach (var statement in module.Body)
            if (statement is ExportDefaultDeclaration { Declaration: CallExpression { Arguments: [ObjectExpression device] } })
                return device;
        return null;
    }

    private static Property? NameProperty(ObjectExpression device) =>
        device.Properties.OfType<Property>().LastOrDefault(p => p.Key is Identifier { Name: "name" } or StringLiteral { Value: "name" });
}
