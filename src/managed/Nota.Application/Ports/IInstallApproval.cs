// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Downloads an agent asks for (specs/143 part C): the musician's approval and the rescan that
// follows a plug-in install. Nota.Mcp's tools call these ports, Nota.App implements them.

namespace Nota.Application;

/// <summary>One thing an agent asks to download or remove (specs/143 contracts/skill-tools.md §
/// IInstallApproval). <paramref name="Kind"/> is the store's own kind (device, instrument, loops …),
/// <paramref name="Source"/> where it comes from (empty when unknown), <paramref name="Action"/>
/// install | update | remove and <paramref name="Store"/> skills | plugins | packs. The prompt
/// turns them into localized text.</summary>
public sealed record InstallItem(string Id, string Name, string Kind, long Size, string License, string Source, string Action,
    string Store);

/// <summary>Asks the musician before anything is downloaded or removed for an agent (FR-016,
/// clarification Q3: one prompt per request). Implemented in Nota.App as a modal prompt.</summary>
public interface IInstallApproval
{
    /// <summary>One prompt for the items; returns the approved subset, empty on deny, cancel, close
    /// or <paramref name="ct"/>. Requests queue behind an open prompt.</summary>
    Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct);
}

/// <summary>Puts requests in a line: a second request waits until the open prompt is answered, and a
/// request withdrawn while it waits is never shown (specs/143 SC-006).</summary>
public sealed class QueuedInstallApproval(IInstallApproval prompt) : IInstallApproval
{
    private readonly SemaphoreSlim _one = new(1, 1);

    public async Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct)
    {
        if (items.Count == 0) return [];
        try { await _one.WaitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return []; }
        try
        {
            if (ct.IsCancellationRequested) return [];
            var approved = await prompt.AskAsync(items, ct).ConfigureAwait(false);
            return ct.IsCancellationRequested ? [] : approved;
        }
        catch (OperationCanceledException) { return []; }
        finally { _one.Release(); }
    }
}

/// <summary>The approval used when no window can ask (headless runs, tests without a script):
/// every request is denied.</summary>
public sealed class DenyingInstallApproval : IInstallApproval
{
    public static DenyingInstallApproval Instance { get; } = new();

    public Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InstallItem>>([]);
}

/// <summary>Rescans Nota's own plug-in folders after a store install or removal, so the catalog lists
/// the change (specs/143 FR-022). Implemented in Nota.App over the plug-in scan; false when it
/// could not scan (no window, or the scan worker is missing).</summary>
public interface IPluginRescan
{
    /// <param name="formats">The formats whose folder changed.</param>
    Task<bool> RescanStoreFoldersAsync(IReadOnlyCollection<string> formats);
}
