// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The user's scripts and tools as the app sees them: the items, what is allowed, drafts, runs
// and listeners. Nota.Scripting implements it (ScriptingService).

using System.Text.Json;
using Nota.Application.Patches;

namespace Nota.Application.Scripts;

public interface IScriptLibrary
{
    /// <summary>Items were added, removed, saved, allowed, disabled or a draft came. Any thread.</summary>
    event Action? Changed;
    /// <summary>The library's items and the open project's; a project's copy shadows the library's.</summary>
    IReadOnlyList<ScriptItem> Items { get; }
    IReadOnlyList<ScriptItem> ProjectItems { get; }
    ScriptItem? Find(Guid id);
    ScriptItem Create(string name, string source = "", ScriptKind kind = ScriptKind.Script);
    /// <summary>Saves a script's text; the reason when its tool name is taken.</summary>
    string? Save(ScriptItem item, string source, bool allowRename = true);
    void SavePatch(ScriptItem item, string source);
    void Rename(ScriptItem item, string name);
    void SetEnabled(ScriptItem item, bool on);
    void SetOrigin(ScriptItem item, ScriptOrigin origin);
    void Delete(ScriptItem item);

    ScriptTrustState TrustOf(ScriptItem item);
    void Allow(ScriptItem item);
    /// <summary>The text last allowed on this computer; null when the item is new here.</summary>
    string? LastAllowed(Guid id);
    /// <summary>Makes the pending draft the item's text; the reason when it can't.</summary>
    string? AllowDraft(ScriptItem item);
    void DiscardDraft(ScriptItem item);

    /// <summary>The boxes a tool patch can use now (the catalogue's operations and the user's tools).</summary>
    IPatchCatalog PatchBlocks();
    /// <summary>A tool patch's lowered script, its errors and its line → box map.</summary>
    CompiledPatch CompilePatch(string source);
    /// <summary>The box an error line of a tool patch's run came from.</summary>
    string? BlockAt(ScriptItem item, int? line);
    /// <summary>The project's tracks (id, name) for a track box's picker.</summary>
    Func<IReadOnlyList<(int Id, string Name)>>? TrackNames { get; }

    /// <summary>Runs an item as one undo step. A failing run is reverted.</summary>
    Task<RunResult> RunAsync(ScriptItem item, Action<ConsoleLine>? console, Func<string, Task<bool>>? confirmDestroy, CancellationToken ct = default);
    /// <summary>Runs an item published as a tool, with these arguments or its defaults.</summary>
    Task<RunResult> RunToolAsync(ScriptItem item, JsonElement? arguments, Func<string, Task<bool>>? confirmDestroy);
    /// <summary>Stops the run going on now; it is reverted.</summary>
    void Stop();

    /// <summary>A listening item wrote to the console. Any thread.</summary>
    event Action<Guid, ConsoleLine>? ListenerConsole;
    /// <summary>A listener started, stopped or turned itself off. Any thread.</summary>
    event Action? ListenersChanged;
    IReadOnlyList<Guid> Listening { get; }
    IReadOnlyList<(ListenerSpec Spec, long Runs, int Failures, bool Enabled)> ListenerState(Guid id);
    /// <summary>Failures in a row after which a listener turns itself off.</summary>
    int MaxListenerFailures { get; }
}

/// <summary>The project's custom devices whose script came from elsewhere and waits to be allowed.</summary>
public interface IDeviceTrust
{
    event Action? Changed;
    IReadOnlyList<WaitingDevice> Waiting();
    void Allow(WaitingDevice device);
}

public readonly record struct WaitingDevice(int Track, int Device, int Chain, string Name);
