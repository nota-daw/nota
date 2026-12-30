// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The service as the app sees it (IScriptLibrary): the parts the runtime, the trust store and
// the patch compiler own.

using System.Text.Json;
using Nota.Application.Patches;
using Nota.Scripting.Runtime;

namespace Nota.Scripting;

public sealed partial class ScriptingService : IScriptLibrary
{
    string? IScriptLibrary.LastAllowed(Guid id) => Trust.LastAllowed(id);
    IPatchCatalog IScriptLibrary.PatchBlocks() => Blocks();

    Task<RunResult> IScriptLibrary.RunToolAsync(ScriptItem item, JsonElement? arguments, Func<string, Task<bool>>? confirmDestroy) =>
        Tools.RunAsync(item, arguments, null, confirmDestroy);
    void IScriptLibrary.Stop() => Host.Stop();
    event Action<Guid, ConsoleLine>? IScriptLibrary.ListenerConsole { add => Host.ListenerConsole += value; remove => Host.ListenerConsole -= value; }
    event Action? IScriptLibrary.ListenersChanged { add => Host.ListenersChanged += value; remove => Host.ListenersChanged -= value; }
    IReadOnlyList<Guid> IScriptLibrary.Listening => Host.Listening;
    IReadOnlyList<(ListenerSpec Spec, long Runs, int Failures, bool Enabled)> IScriptLibrary.ListenerState(Guid id) => Host.ListenerState(id);
    int IScriptLibrary.MaxListenerFailures => ScriptHost.MaxListenerFailures;
}
