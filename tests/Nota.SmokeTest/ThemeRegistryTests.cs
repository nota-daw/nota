// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Community themes (IThemeRegistry): the theme registry's index.json, read from a local file
// as the published one would be. Also runnable alone:
// `dotnet run --project tests/Nota.SmokeTest -- --theme-registry [index URL or path]`.

using Nota.Application;
using Nota.Infrastructure;
using static Nota.SmokeTest.PluginStoreTests;

namespace Nota.SmokeTest;

internal static class ThemeRegistryTests
{
    private const string Index = """
        {
         "schema": 1,
         "generated": "2026-12-04T12:00:00Z",
         "themes": [
          { "id": "midnight-tide", "name": "Midnight Tide", "kind": "dark",
            "theme": { "formatVersion": 1, "id": "midnight-tide", "name": "Midnight Tide", "kind": "dark", "colors": { "Accent": "#3DDBC8" } } },
          { "id": "half", "name": "Half" },
          { "id": "../escape", "name": "Escape", "kind": "dark", "theme": { "id": "../escape" } },
          { "id": "paper-mint", "name": "Paper Mint", "kind": "light",
            "theme": { "formatVersion": 1, "id": "paper-mint", "name": "Paper Mint", "kind": "light", "colors": {} } }
         ]
        }
        """;

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        var themes = ThemeRegistry.Parse(Index);
        yield return (themes.Select(t => t.Id).SequenceEqual(["midnight-tide", "paper-mint"]),
            "theme registry: the index lists its themes in order; a half entry or an unsafe id is skipped");
        yield return (themes[0] is { Name: "Midnight Tide", Kind: "dark" } t && t.Json.Contains("\"Accent\": \"#3DDBC8\"", StringComparison.Ordinal),
            "…each with its name, kind and the theme file's JSON for the app to validate");
        yield return (Throws(() => ThemeRegistry.Parse(Index.Replace("\"schema\": 1", "\"schema\": 9"))),
            "…a newer index schema asks for a newer Nota");

        var tmp = Directory.CreateTempSubdirectory("nota-theme-registry-test-").FullName;
        try
        {
            var file = Path.Combine(tmp, "index.json");
            File.WriteAllText(file, Index);
            var fetched = new ThemeRegistry(Path.Combine(tmp, "cache"), file).FetchAsync().GetAwaiter().GetResult();
            yield return (fetched.Count == 2, "…a local index (NOTA_THEME_REGISTRY) is read as the published one");

            File.WriteAllText(file, "{ not json");
            bool damaged = false;
            try { new ThemeRegistry(Path.Combine(tmp, "cache"), file).FetchAsync().GetAwaiter().GetResult(); }
            catch (StoreException) { damaged = true; }
            yield return (damaged, "…a damaged index is a StoreException to show in place, nothing else thrown at the UI");

            bool StoreErrorFor(string json, string cache)
            {
                File.WriteAllText(file, json);
                try { new ThemeRegistry(Path.Combine(tmp, cache), file).FetchAsync().GetAwaiter().GetResult(); }
                catch (StoreException) { return true; }
                return false;
            }
            yield return (StoreErrorFor("""{ "schema": 1 }""", "cache-missing")
                          && StoreErrorFor("""{ "schema": 1, "themes": 5 }""", "cache-wrong-type"),
                "…so is an index whose themes list is missing or not a list");
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    /// <summary>Reads a real index (the published one by default) and lists what it holds.</summary>
    public static int Live(string? source)
    {
        try
        {
            var root = Directory.CreateTempSubdirectory("nota-theme-registry-live-").FullName;
            var themes = new ThemeRegistry(root, source ?? ThemeRegistry.DefaultIndexUrl).FetchAsync(refresh: true).GetAwaiter().GetResult();
            foreach (var t in themes) Console.WriteLine($"  {t.Id} — {t.Name} ({t.Kind}, {t.Json.Length} chars)");
            Console.WriteLine($"{themes.Count} theme(s)");
            return 0;
        }
        catch (StoreException e)
        {
            Console.WriteLine($"FAILED: {e.Message}");
            return 1;
        }
    }
}
