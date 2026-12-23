// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Browser;

namespace Nota.Presentation;

/// <summary>Refresh metadata on the rows captured at rebuild time, independently
/// of the selected project. Ignore queued updates after a newer rebuild.</summary>
internal static class ProjectSummaryRefresh
{
    internal static Task ReadAsync(IProjectSummaries reader, List<BrowserItem> rows, CancellationToken token)
    {
        var ctx = SynchronizationContext.Current;
        return Task.Run(() =>
        {
            foreach (var row in rows)
            {
                if (token.IsCancellationRequested) return;
                Nota.Application.Browser.ProjectSummary? sum;
                try { sum = reader.Get(row.Path); } catch { sum = null; }
                if (sum is null) continue;
                void Publish()
                {
                    if (!token.IsCancellationRequested) row.Summary = sum;
                }
                if (ctx is null) Publish();
                else ctx.Post(_ => Publish(), null);
            }
        });
    }
}
