// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Every text the library shows. It carries its own English, so it works alone; an app that has
// translations gives a Lookup, asked first each time. Nota points it at its language files.

using System.Globalization;
using System.Text.Json;

namespace Nota.UI;

/// <summary>The texts the library shows, in English unless the app supplies its own.</summary>
public static class UiText
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Texts = new(Load);

    /// <summary>The app's own text for a key and its values, already formatted; null keeps the library's English.</summary>
    public static Func<string, object?[], string?>? Lookup { get; set; }

    /// <summary>The library's English: every key with its pattern.</summary>
    public static IReadOnlyDictionary<string, string> English => Texts.Value;

    /// <summary>The text of <paramref name="key"/>.</summary>
    public static string Get(string key) => Format(key);

    /// <summary>The text of <paramref name="key"/> with {0}, {1}… filled from <paramref name="values"/>.</summary>
    public static string Format(string key, params object?[] values)
    {
        if (Lookup?.Invoke(key, values) is { } own) return own;
        if (!English.TryGetValue(key, out var pattern)) return key;
        return values.Length == 0 ? pattern : string.Format(CultureInfo.CurrentCulture, pattern, values);
    }

    private static IReadOnlyDictionary<string, string> Load()
    {
        using var s = typeof(UiText).Assembly.GetManifestResourceStream("Nota.UI.texts.en.json")
            ?? throw new InvalidOperationException("The library's texts are not embedded.");
        // Read as a document: a trimmed app (a web page, a phone) has no serializer that works by reflection.
        using var json = JsonDocument.Parse(s);
        return json.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }
}
