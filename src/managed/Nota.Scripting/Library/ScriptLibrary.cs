// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The user's scripts and tools on this machine (specs/127 data-model.md § Library):
// scripting/library/<id>.js (the source) and <id>.tool.json (name, kind, version, metadata,
// enabled and a pending draft). Message thread.

using System.Text.Json;
using Nota.Scripting.Model;

namespace Nota.Scripting.Library;

public sealed class ScriptLibrary
{
    private readonly string _dir;

    public ScriptLibrary(string scriptingDir) => _dir = Path.Combine(scriptingDir, "library");

    public IReadOnlyList<ScriptItem> Load()
    {
        var items = new List<ScriptItem>();
        if (!Directory.Exists(_dir)) return items;
        foreach (string meta in Directory.EnumerateFiles(_dir, "*.tool.json"))
        {
            try
            {
                var item = JsonSerializer.Deserialize<ScriptItem>(File.ReadAllText(meta), Json);
                if (item is null) continue;
                string src = Path.Combine(_dir, item.Id + Ext(item.Kind));
                item.Source = File.Exists(src) ? File.ReadAllText(src) : "";
                item.Origin = ScriptOrigin.Library;
                items.Add(item);
            }
            catch (Exception) { }   // a broken file is skipped, not fatal
        }
        return items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void Save(ScriptItem item)
    {
        Directory.CreateDirectory(_dir);
        Write(Path.Combine(_dir, item.Id + Ext(item.Kind)), item.Source);
        Write(Path.Combine(_dir, item.Id + ".tool.json"), Meta(item));
    }

    public void Delete(Guid id)
    {
        foreach (string ext in new[] { ".js", ".patch.json", ".tool.json" })
        {
            string path = Path.Combine(_dir, id + ext);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    /// <summary>A script's source is <c>&lt;id&gt;.js</c>, a tool patch's <c>&lt;id&gt;.patch.json</c> (data-model.md § Storage).</summary>
    public static string Ext(ScriptKind kind) => kind == ScriptKind.ToolPatch ? ".patch.json" : ".js";

    /// <summary>The item's metadata without its source (the source is its own file).</summary>
    public static string Meta(ScriptItem item)
    {
        string source = item.Source;
        item.Source = "";
        try { return JsonSerializer.Serialize(item, Json); }
        finally { item.Source = source; }
    }

    public static ScriptItem? ReadMeta(string json) => JsonSerializer.Deserialize<ScriptItem>(json, Json);

    private static void Write(string path, string text)
    {
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path, true);
    }

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
