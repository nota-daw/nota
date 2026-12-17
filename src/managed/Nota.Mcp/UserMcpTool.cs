// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A user tool in the MCP server's tool collection (specs/127 contracts/user-tools-mcp.md):
// listed with its schema and safety hints, called through IUserToolSource. A failed run is an
// error result with the console's message; the run itself was reverted.

using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Nota.Mcp;

internal sealed class UserMcpTool(IUserToolSource source, UserToolInfo info) : McpServerTool
{
    public UserToolInfo Info { get; } = info;

    public override Tool ProtocolTool { get; } = new()
    {
        Name = info.Name,
        Title = info.Title,
        Description = info.Description,
        InputSchema = JsonDocument.Parse(info.SchemaJson).RootElement.Clone(),
        Annotations = new ToolAnnotations
        {
            ReadOnlyHint = info.Safety == Safety.Read,
            DestructiveHint = info.Safety == Safety.Destroy,
        },
    };

    public override IReadOnlyList<object> Metadata => [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        var args = new Dictionary<string, JsonElement>();
        if (request.Params?.Arguments is { } given)
            foreach (var (k, v) in given) args[k] = v;
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(args));
        try
        {
            string result = await source.InvokeAsync(Info.Name, doc.RootElement.Clone(), cancellationToken).ConfigureAwait(false);
            return new CallToolResult { Content = [new TextContentBlock { Text = result }] };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = e.Message }] };
        }
    }
}
