// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Running the open script, and allowing what came from elsewhere: the item, its draft, the
// project's items and custom devices.

using Nota.Application.Localization;
using Nota.Application.Scripts;

namespace Nota.Presentation.Scripts;

public sealed partial class ScriptsModel
{
    public async Task RunOrStopAsync()
    {
        if (_run is not null) { Library.Stop(); return; }
        if (Item is not { } item) return;
        if (Dirty && !Save()) return;
        ErrorLine?.Invoke(null);
        _run = new CancellationTokenSource();
        HeaderChanged?.Invoke();
        try
        {
            var result = await Library.RunAsync(item, line => onUi(() => Console?.Invoke(line)), ConfirmDestroyAsync, _run.Token);
            Summarize(item, result);
        }
        finally
        {
            _run.Dispose();
            _run = null;
            HeaderChanged?.Invoke();
        }
    }

    /// <summary>Stop a running script (it is reverted) — before the project closes or Nota quits.</summary>
    public async Task StopAsync()
    {
        if (_run is null) return;
        Library.Stop();
        while (_run is not null) await Task.Delay(20);
    }

    // Asked from the script's thread.
    private Task<bool> ConfirmDestroyAsync(string what)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        onUi(async () =>
        {
            try { answer.SetResult(await ask(Loc.T("scripts.confirm.title"), Loc.F("scripts.confirm.message", Item?.Name ?? "", what), Loc.T("scripts.confirm.allow"))); }
            catch (Exception e) { answer.SetException(e); }
        });
        return answer.Task;
    }

    private void Summarize(ScriptItem item, RunResult r)
    {
        string ran = Loc.F("scripts.run.ran", item.Name, elapsed(r.Elapsed));
        if (r.Ok)
        {
            string tail = r.LeftUndoStep ? Loc.T("scripts.run.one_undo_step") : Loc.T("scripts.run.nothing_changed");
            string result = r.ResultJson is { Length: > 0 } j && j != "null" ? " · " + Shorten(j, 120) : "";
            Console?.Invoke(new ConsoleLine(DateTimeOffset.Now, ConsoleKind.Summary, ran + " · " + tail + result));
            Status?.Invoke(ran);
            return;
        }
        string where = r.ErrorLine is { } l ? Loc.F("scripts.run.line", l) + ": " : "";
        string after = r.Reverted ? Loc.T("scripts.run.reverted") : Loc.T("scripts.run.nothing_changed");
        Console?.Invoke(new ConsoleLine(DateTimeOffset.Now, ConsoleKind.Error, where + r.Error + " · " + after, r.ErrorLine));
        ErrorLine?.Invoke(r.ErrorLine);
        Status?.Invoke(Loc.F("scripts.run.failed", item.Name));
    }

    private static string Shorten(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    // ---- trust and drafts -------------------------------------------------------------------

    /// <summary>The project's scripts that wait to be allowed.</summary>
    public IReadOnlyList<ScriptItem> WaitingScripts() => Library.ProjectItems.Where(Untrusted).ToList();

    // T105: custom devices from outside this Nota wait for the same Allow (FR-014).
    private void ShowProjectTrust()
    {
        int scripts = WaitingScripts().Count, waiting = devices.Waiting().Count;
        if (scripts + waiting == 0) _projectTrustDismissed = false;
        ProjectTrustChanged?.Invoke(scripts + waiting == 0 || _projectTrustDismissed ? null
            : waiting == 0 ? Loc.Plural("scripts.trust.project", scripts)
            : scripts == 0 ? Loc.Plural("scripts.trust.project_devices", waiting)
            : Loc.Plural("scripts.trust.project", scripts) + " " + Loc.Plural("scripts.trust.project_and_devices", waiting));
    }

    public void KeepProjectOff()
    {
        _projectTrustDismissed = true;
        Refresh();
    }

    public async Task AllowProjectAsync()
    {
        var items = WaitingScripts();
        var waiting = devices.Waiting();
        int count = items.Count + waiting.Count;
        if (count == 0) return;
        string names = string.Join(", ", items.Select(i => i.Name).Concat(waiting.Select(d => d.Name)));
        if (!await ask(Loc.T("scripts.trust.allow_all"), Loc.F("scripts.trust.allow_all_confirm", count, names), Loc.T("scripts.trust.allow_all")))
            return;
        foreach (var i in items) Library.Allow(i);
        foreach (var d in waiting) devices.Allow(d);
    }

    /// <summary>The user reviewed <paramref name="items"/> and allowed some of them.</summary>
    public void Reviewed(IReadOnlyList<ScriptItem> items, IReadOnlyList<ScriptItem> allowed)
    {
        foreach (var i in allowed) Library.Allow(i);
        if (allowed.Count > 0 && allowed.Count < items.Count) _projectTrustDismissed = false;
        Refresh();
    }

    public void AllowItem()
    {
        if (Item is { } item) Library.Allow(item);
    }

    public void ToggleDraft()
    {
        if (Item?.Draft is null) return;
        if (Dirty) Save();
        ShowingDraft = !ShowingDraft;
        Show(keepText: false);
    }

    public void DiscardDraft()
    {
        if (Item is not { } item) return;
        ShowingDraft = false;
        Library.DiscardDraft(item);
    }

    public void AllowDraft()
    {
        if (Item is not { } item) return;
        if (Library.AllowDraft(item) is { } problem)
        {
            Problem?.Invoke(problem);
            return;
        }
        ShowingDraft = false;
        Dirty = false;
        Show(keepText: false);
    }
}
