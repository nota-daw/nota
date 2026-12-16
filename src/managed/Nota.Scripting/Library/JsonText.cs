// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A text field of a shared file (.notadevice, .notatool): read without throwing, so a field of
// the wrong type refuses the file with its reason instead of breaking the import or the list.

using System.Text.Json.Nodes;

namespace Nota.Scripting.Library;

internal static class JsonText
{
    /// <summary>The field's text; null when it is missing or not a string.</summary>
    public static string? Of(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
}
