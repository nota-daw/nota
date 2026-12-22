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
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class DownloadTools(IServiceProvider services)
{
    private readonly SkillStoreTools _skills = new(services);
    private readonly StoreTools _stores = new(services);

    [McpServerTool(Name = "list_downloads"), ToolSafety(Safety.Read), Description(
        "Skills, plugins or packs Nota can download, with the version in Nota. filter: text (or a skill kind); more: ids that did not fit.")]
    public async Task<DownloadListing> ListDownloads([Description("skills, plugins or packs")] string source, string? filter = null,
        bool refresh = false, CancellationToken ct = default)
    {
        if (!IsSkills(source))
            return DownloadListing.Of(await _stores.ListStoreItems(source, filter, refresh, ct).ConfigureAwait(false), i => i.Id);
        var listing = await _skills.ListRegistrySkills(filter, refresh, ct).ConfigureAwait(false);
        return DownloadListing.Of(listing.Skills, s => s.Id, listing.Stale);
    }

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

    /// <summary>What a source has, kept short enough for a small model's context (the Assistant cuts a
    /// tool's result at 6,000 characters): whole items while they fit, then ids, then a count.</summary>
    public sealed record DownloadListing(int Total, bool Stale, object[] Items, string[]? More, string? Hint)
    {
        public const int MaxChars = 5500;
        private const int ItemChars = 3000;

        internal static DownloadListing Of<T>(IReadOnlyList<T> all, Func<T, string> id, bool stale = false) where T : class
        {
            int used = 200, shown = 0;
            while (shown < all.Count)
            {
                used += JsonSerializer.Serialize(all[shown], McpJsonUtilities.DefaultOptions).Length + 1;
                if (used > ItemChars && all.Count > shown + 1 || used > MaxChars) break;
                shown++;
            }
            var items = all.Take(shown).ToArray<object>();
            if (shown == all.Count) return new(all.Count, stale, items, null, null);
            used = 200 + items.Sum(i => JsonSerializer.Serialize(i, McpJsonUtilities.DefaultOptions).Length + 1);
            var more = all.Skip(shown).Select(id).TakeWhile(x => (used += x.Length + 3) <= MaxChars).ToArray();
            int left = all.Count - shown - more.Length;
            return new(all.Count, stale, items, more, "Pass a word of the name as filter to see one's details" + (left > 0 ? $"; {left} more are not listed." : "."));
        }
    }

    private static bool IsSkills(string? source) => string.Equals(source?.Trim(), "skills", StringComparison.OrdinalIgnoreCase);
}
