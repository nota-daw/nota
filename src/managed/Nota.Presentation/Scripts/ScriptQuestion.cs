// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The question a run asks before it destroys something. The script's thread asks and waits; the
// window shows it on the UI thread.

using Nota.Application.Localization;

namespace Nota.Presentation.Scripts;

internal static class ScriptQuestion
{
    public static Task<bool> DestroyAsync(Func<string, string, string, Task<bool>> ask, Action<Action> onUi, Func<string> name, string what)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        onUi(async () =>
        {
            try { answer.SetResult(await ask(Loc.T("scripts.confirm.title"), Loc.F("scripts.confirm.message", name(), what), Loc.T("scripts.confirm.allow"))); }
            catch (Exception e) { answer.SetException(e); }
        });
        return answer.Task;
    }
}
