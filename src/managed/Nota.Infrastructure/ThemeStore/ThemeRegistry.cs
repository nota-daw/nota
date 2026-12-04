// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The community theme registry's index.json (github.com/nota-daw/nota-themes-registry — its
// README documents the format). The registry's CI validates every theme and publishes the
// index on GitHub Pages when a pull request merges into main; Nota reads only that file, like
// the plugin and sample stores, and validates each theme again before showing it.

using System.Text.Json;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

public sealed class ThemeRegistry : IThemeRegistry
{
    public const string DefaultIndexUrl = "https://nota-daw.github.io/nota-themes-registry/index.json";

    /// <summary>Highest index schema this build understands.</summary>
    public const int SupportedSchema = 1;

    private readonly RegistryClient _registry;

    public ThemeRegistry() : this(NotaPaths.SubDir("theme-store")) { }

    /// <param name="root">Cache folder (tests pass a temp dir).</param>
    /// <param name="indexSource">Index URL or local path; defaults to NOTA_THEME_REGISTRY, then the public registry.</param>
    public ThemeRegistry(string root, string? indexSource = null, HttpMessageHandler? handler = null)
    {
        Directory.CreateDirectory(root);
        var env = Environment.GetEnvironmentVariable("NOTA_THEME_REGISTRY");
        _registry = new RegistryClient(indexSource ?? (string.IsNullOrEmpty(env) ? DefaultIndexUrl : env),
                                       Path.Combine(root, "registry-index.json"), "theme registry", "Nota-ThemeStore", handler);
    }

    public async Task<IReadOnlyList<RegistryTheme>> FetchAsync(bool refresh = false, CancellationToken ct = default)
    {
        // A damaged index (bad JSON, "themes" missing or not an array) is a StoreException wherever
        // it is noticed: in the check before caching, or when reading the cached copy.
        try
        {
            var json = await _registry.FetchIndexAsync(refresh, j => Parse(j), ct).ConfigureAwait(false);
            return Parse(json);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new StoreException(Loc.T("theme_store.index_damaged"), e);
        }
    }

    /// <summary>The themes of an index, in its order. An entry without an id, a name or a theme
    /// object is left out; the theme file itself is checked by the app.</summary>
    public static IReadOnlyList<RegistryTheme> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int schema = root.TryGetProperty("schema", out var s) && s.TryGetInt32(out var n) ? n : 0;
        if (schema is < 1 or > SupportedSchema)
            throw new StoreException(Loc.T("theme_store.needs_newer_nota"));

        var list = new List<RegistryTheme>();
        foreach (var entry in root.GetProperty("themes").EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object
                || !entry.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
                || !entry.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || !entry.TryGetProperty("theme", out var theme) || theme.ValueKind != JsonValueKind.Object)
                continue;
            var kind = entry.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString()! : "";
            if (!RegistryClient.IsValidId(id.GetString()!)) continue;
            list.Add(new RegistryTheme(id.GetString()!, name.GetString()!, kind, theme.GetRawText()));
        }
        return list;
    }
}
