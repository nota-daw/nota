// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The user tools as MCP, the Assistant, the palette, keys and MIDI see them (specs/127 research
// R7, FR-007, FR-008): allowed and enabled items with a valid declaration, nothing else — a
// draft or an untrusted item is never callable. A call runs the tool with its declared ceiling
// (FR-010); the caller (the Assistant, an MCP client) has already answered for destroying tools.
// Also the AI's authoring seam (FR-011a): drafts only.

using System.Text.Json;
using Nota.Application.Palette;
using Nota.Application.Tools;
using Nota.Mcp;
using Nota.Scripting.Model;
using Nota.Scripting.Runtime;

namespace Nota.Scripting.Tools;

public sealed class UserToolRegistry : IUserToolSource, IUserToolCommandSource, IScriptDrafts
{
    private readonly ScriptingService _service;
    private IReadOnlyList<(ScriptItem Item, UserToolInfo Info)> _published = [];

    public event Action? Changed;

    internal UserToolRegistry(ScriptingService service)
    {
        _service = service;
        _service.Changed += Rebuild;
    }

    public IReadOnlyList<UserToolInfo> Tools => _published.Select(p => p.Info).ToList();

    public IReadOnlyList<UserToolCommand> Commands => _published
        .Select(p => new UserToolCommand(p.Item.Id, p.Item.Name, p.Info.Name, p.Info.Description)).ToList();

    /// <summary>The item behind a published tool (palette, key and MIDI run by item id).</summary>
    public ScriptItem? ItemOf(string name) => _published.FirstOrDefault(p => p.Info.Name == name).Item;

    internal void Rebuild()
    {
        var next = _service.Items
            .Where(i => i.Tool is not null && _service.TrustOf(i) == ScriptTrustState.Allowed)
            .Select(i => (i, new UserToolInfo(i.Id, i.Tool!.ToolName, i.Tool.Name, i.Tool.PublishedDescription, i.Tool.SchemaJson(), i.Tool.Can)))
            .ToList();
        bool same = next.Count == _published.Count && next.Zip(_published).All(p => p.First.Item2 == p.Second.Info);
        _published = next;
        if (!same) Changed?.Invoke();
    }

    public async Task<string> InvokeAsync(string name, JsonElement arguments, CancellationToken ct)
    {
        var item = ItemOf(name) ?? throw new InvalidOperationException($"There is no user tool called {name}");
        var result = await RunAsync(item, arguments, null, _ => Task.FromResult(true), ct).ConfigureAwait(false);
        if (!result.Ok) throw new InvalidOperationException(result.ErrorLine is { } l ? $"Line {l}: {result.Error}" : result.Error);
        return result.ResultJson is null or "null" ? "\"ok\"" : result.ResultJson;
    }

    /// <summary>Run a published tool with these arguments (the palette's form, a key, MIDI).</summary>
    public Task<RunResult> RunAsync(ScriptItem item, JsonElement? arguments, Action<ConsoleLine>? console,
        Func<string, Task<bool>>? confirmDestroy, CancellationToken ct = default)
    {
        if (item.Tool is not { } tool || _service.TrustOf(item) != ScriptTrustState.Allowed)
            return Task.FromResult(new RunResult(false, null, $"{item.Name} is off", null, TimeSpan.Zero, false, false));
        return _service.Host.RunAsync(new RunRequest(_service.CodeOf(item), item.Name, tool.Can, arguments, ScriptLimits.OneShot, confirmDestroy, console), ct);
    }

    // ---- IScriptDrafts (ScriptTools) ----------------------------------------------------------

    public IReadOnlyList<UserToolSummary> List() => _service.Items.Select(i => new UserToolSummary(
        i.Id, i.Name, i.Tool?.Slug, i.Kind == ScriptKind.Script ? "script" : "toolPatch",
        i.Tool is { } t ? CatalogBridge.Word(t.Can) : null, i.Enabled,
        _service.TrustOf(i).ToString().ToLowerInvariant(), i.Draft is not null)).ToList();

    /// <summary>The item open in the app's Scripts panel (set by the app's AssistantFocus).</summary>
    public Guid? Focused { get; set; }

    public UserToolSource? Read(Guid id) => _service.Find(id) is { } i
        ? new UserToolSource(i.Id, i.Name, i.Source, i.Draft?.Source, i.Draft?.Request,
            i.Tool is { } t ? JsonSerializer.Serialize(new { name = t.Name, description = t.Description, can = CatalogBridge.Word(t.Can), schema = JsonDocument.Parse(t.SchemaJson()).RootElement }) : null)
        : null;

    public Guid Draft(Guid? id, string source, string by, string request) => Draft(id, source, by, request, ScriptKind.Script);

    /// <summary>A tool patch's draft (draft_tool_patch, T075): the patch must compile.</summary>
    public Guid DraftPatch(Guid? id, string patch, string by, string request)
    {
        var compiled = _service.CompilePatch(patch);
        if (!compiled.Ok) throw new ArgumentException(string.Join("; ", compiled.Errors.Take(5)));
        return Draft(id, patch, by, request, ScriptKind.ToolPatch);
    }

    private Guid Draft(Guid? id, string source, string by, string request, ScriptKind kind)
    {
        var (tool, error, line) = _service.Host.Declare(_service.CodeOf(kind, source));
        if (error is not null) throw new ArgumentException(line is { } l ? $"Line {l}: {error}" : error);
        ScriptItem item;
        if (id is { } existing)
        {
            item = _service.Find(existing) ?? throw new ArgumentException($"There is no script with id {existing}");
            if (item.Kind != kind)
                throw new ArgumentException(item.Kind == ScriptKind.ToolPatch
                    ? "That item is a tool patch: draft it with draft_tool_patch" : "That item is a script: draft it with draft_user_tool");
        }
        else
        {
            // A new item starts as an empty, allowed item whose whole text is the draft.
            item = _service.Create(tool?.Name ?? (kind == ScriptKind.ToolPatch ? "New patch" : "New script"), "", kind);
        }
        if (tool is not null && _service.Clash(item.Id, tool) is { } clash) throw new ArgumentException(clash);
        item.Draft = new Draft(source, by, request, DateTimeOffset.Now);
        _service.SaveMeta(item);
        return item.Id;
    }
}
