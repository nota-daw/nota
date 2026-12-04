// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Reads a settings.json string field that a hand edit may have turned into something else
// (spec 121, FR-008). The graphics fields are read twice: early in Main, where any non-string
// already means Automatic, and later by the settings service, which would otherwise reject the
// whole file over one wrong value and start every preference from defaults. Here a number, bool,
// null, object or array reads as "" (Automatic) and the rest of the file loads as usual.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nota.Application.Graphics;

public sealed class LenientStringConverter : JsonConverter<string>
{
    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return reader.GetString() ?? "";
        reader.Skip();   // steps over a whole object or array; a no-op for a single value
        return "";
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value ?? "");
}
