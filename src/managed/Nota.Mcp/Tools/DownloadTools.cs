// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — downloads an agent asks for (specs/143 part C, contracts/skill-tools.md): three
// tools over three sources — the Nota skill registry ("skills"), Nota's plug-in store
// ("plugins") and its sample-pack store ("packs"). One tool per action instead of one per
// source keeps the tool list inside its budget (research R9). Each install or removal asks the
// musician once through IInstallApproval for all its items, so the Assistant shows no card of
// its own (AsksMusician), and answers one outcome per item.

using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class DownloadTools(IServiceProvider services)
{
    private readonly SkillStoreTools _skills = new(services);
    private readonly StoreTools _stores = new(services);

    [McpServerTool(Name = "list_downloads"), ToolSafety(Safety.Read), Description(
        "Skills (filter: kind; stale: cached), plugins or packs (filter: text) Nota can download, with installed versions.")]
    public async Task<object> ListDownloads([Description("skills, plugins or packs")] string source, string? filter = null,
        bool refresh = false, CancellationToken ct = default) =>
        IsSkills(source)
            ? await _skills.ListRegistrySkills(filter, refresh, ct).ConfigureAwait(false)
            : await _stores.ListStoreItems(source, filter, refresh, ct).ConfigureAwait(false);

    [McpServerTool(Name = "install_downloads"), ToolSafety(Safety.Destroy), AsksMusician, Description(
        "Install ids from list_downloads; Nota asks the musician once. update: newer skills. Plug-ins answer pluginIds, "
        + "or vendorUrl if not in the store.")]
    public async Task<object> InstallDownloads(string source, string[] ids, bool update = false, CancellationToken ct = default) =>
        IsSkills(source)
            ? await _skills.InstallSkills(ids, update, ct).ConfigureAwait(false)
            : await _stores.InstallStoreItems(source, ids, ct).ConfigureAwait(false);

    [McpServerTool(Name = "remove_downloads"), ToolSafety(Safety.Destroy), AsksMusician, Description(
        "Remove downloaded ids; Nota asks the musician once.")]
    public async Task<object> RemoveDownloads(string source, string[] ids, CancellationToken ct = default) =>
        IsSkills(source)
            ? await _skills.RemoveSkills(ids, ct).ConfigureAwait(false)
            : await _stores.RemoveStoreItems(source, ids, ct).ConfigureAwait(false);

    private static bool IsSkills(string? source) => string.Equals(source?.Trim(), "skills", StringComparison.OrdinalIgnoreCase);
}
