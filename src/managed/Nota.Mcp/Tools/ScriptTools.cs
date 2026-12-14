// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — writing user tools (specs/127 contracts/user-tools-mcp.md § Authoring, FR-011a).
// The AI reads the user's scripts and writes drafts. A draft is not callable and does nothing
// until the user presses Allow in the Scripts panel; nothing here can allow, delete or trust.

using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType, FeatureGate(Nota.Application.Features.FeatureFlags.Scripting)]
public sealed class ScriptTools(EditHistory editHistory, IEngineDispatch dispatch, IArrangementRefresh refresh, IServiceProvider services)
    : ToolGroup(dispatch, refresh, editHistory.BeginGroup, editHistory.EndGroup)
{
    private IScriptDrafts Drafts => services.GetService<IScriptDrafts>()
        ?? throw new InvalidOperationException("Scripts are not available in this session");

    [McpServerTool(Name = "list_user_tools"), ToolSafety(Safety.Read), Description(
        "List the user's scripts and tools (Scripts panel): id, name, slug (its operation is user_<slug>), kind, "
        + "can (read / change / destroy), enabled, trust (allowed, untrusted, disabled) and whether a draft waits for the user.")]
    public Task<IReadOnlyList<UserToolSummary>> ListUserTools() => Read(() => Drafts.List());

    [McpServerTool(Name = "read_user_tool"), ToolSafety(Safety.Read), Description(
        "Read a script or tool by id: its allowed source, its declaration (name, description, can, JSON schema) and the pending draft if any. "
        + "Without an id, reads the one the user has open in the Scripts panel.")]
    public Task<UserToolSource> ReadUserTool([Description("The item's id from list_user_tools; omit for the one open in the Scripts panel")] string? id = null)
        => Read(() =>
        {
            Guid target = id is { Length: > 0 } ? ParseId(id)
                : Drafts.Focused ?? throw new ArgumentException("No script is open in the Scripts panel: pass an id from list_user_tools");
            return Drafts.Read(target) ?? throw new ArgumentException($"There is no script with id {target}");
        });

    [McpServerTool(Name = "draft_user_tool"), ToolSafety(Safety.Change), Description(
        "Write a script or user tool as a DRAFT for the user to review: JavaScript calling Nota's operations as "
        + "nota.<operation>({ ...args }) (the same names and arguments as these MCP tools), synchronously. "
        + "To make a tool: export default tool({ name, description, can: \"read\"|\"change\"|\"destroy\", "
        + "params: { x: number(min, max, default, unit) | int(min, max, default) | percent(default) | ms(min, max, default) | "
        + "yesNo(default) | text(default) | choice([..], default) | track() | clip() | device() }, run(args) { ... return result } }). "
        + "Also log(...), warn(...), clamp(v, lo, hi), jitter(range), seed(n); no timers, require or fetch. "
        + "Omit id to make a new item, or pass an id to replace that item's draft. The draft does nothing until the "
        + "user presses Allow in the Scripts panel; their allowed version keeps running meanwhile. "
        + "Fails with line and column when the source does not parse or its declaration is invalid.")]
    public Task<string> DraftUserTool(
        [Description("JavaScript source")] string source,
        [Description("The item to draft for (from list_user_tools); omit for a new one")] string? id = null,
        [Description("What the user asked for, in a few words, shown above the draft")] string? request = null)
        => Read(() => Drafts.Draft(id is null ? null : ParseId(id), source,
            AssistantToken.CanBeCanceled ? "assistant" : "mcp", request ?? "").ToString());

    [McpServerTool(Name = "draft_tool_patch"), ToolSafety(Safety.Change), Description(
        "Write a TOOL PATCH (boxes and wires, for users who do not code) as a DRAFT for the user to review. "
        + "The patch is JSON: { \"format\": \"nota.patch\", \"formatVersion\": 1, \"kind\": \"tool\", \"meta\": { \"name\", \"description\" }, "
        + "\"blocks\": [ { \"id\", \"type\", \"params\": { input: value set on the box } } ], "
        + "\"wires\": [ { \"from\": \"block.port\", \"to\": \"block.port\" } ], \"layout\": { id: [x, y] } }. "
        + "Box types: event.run (the tool's run; output fired) and event.<transportStart|transportStop|bar|beat|section|tempo|macro|param|"
        + "midiNote|midiCc|selection|clipLaunch|sceneLaunch> (output fired plus the event's fields, e.g. bar.bar; params onStop "
        + "restore|keep and filters); op.<operation> for any of these MCP tools (input run, its arguments as inputs, outputs done and result); "
        + "user.<slug> for the user's tools; logic.if (run, value, op is yes|=|≠|<|≤|>|≥, than; outputs yes, no), logic.forEach (run, list; "
        + "each, item, index, done), logic.repeat (run, times), logic.print (run, value), logic.math (a, op + − × ÷ mod min max power, b; out), "
        + "logic.compare, logic.and, logic.or, logic.not; value.number|text|yesNo|track (params value; out), value.random (min, max), "
        + "value.param (a tool parameter: name, kind number|int|yesNo|text|track, min, max, default), value.get (from, path), "
        + "list.make (a..d), list.range (count), list.length, list.get. Event outputs go to run inputs; values to value inputs. "
        + "Omit id to make a new patch. Fails, naming the box or wire, when it does not compile. The user allows it in the Scripts panel.")]
    public Task<string> DraftToolPatch(
        [Description("The patch document, as JSON text")] string patch,
        [Description("The tool patch to draft for (from list_user_tools); omit for a new one")] string? id = null,
        [Description("What the user asked for, in a few words, shown above the draft")] string? request = null)
        => Read(() => Drafts.DraftPatch(id is null ? null : ParseId(id), patch,
            AssistantToken.CanBeCanceled ? "assistant" : "mcp", request ?? "").ToString());

    private static Guid ParseId(string id) =>
        Guid.TryParse(id, out var g) ? g : throw new ArgumentException($"\"{id}\" is not an item id");
}
