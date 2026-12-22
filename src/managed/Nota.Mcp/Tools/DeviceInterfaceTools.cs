// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — one interface for every device (specs/143 part A). Built-in devices with a profile
// are read and set in units by their profile's methods; every device, hosted plug-ins included,
// also has its raw parameters. Replaces the per-device read/set tools (contracts/migration.md).

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Nota.Engine;
using Nota.Mcp.Devices;
using Nota.Mcp.Skills;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class DeviceInterfaceTools(IServiceProvider services, TrackCollection tracks, Transport transport, EditHistory history,
    IEngineDispatch dispatch, IArrangementRefresh refresh) : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    // The undo group spans several dispatched calls, so this class needs the dispatcher itself too.
    private readonly IEngineDispatch _ui = (IEngineDispatch)services.GetService(typeof(IEngineDispatch))!;
    private readonly IArrangementRefresh _redraw = (IArrangementRefresh)services.GetService(typeof(IArrangementRefresh))!;

    public sealed record ProfileInfo(string Slug, int Version, string? Guide, string? SetGuide, ValueSpec[] Values,
        PartSpec[] Parts, ReadoutSpec[] Readouts, ValueSpec[] ReadOptions, ActionSpec[] Actions);
    public sealed record DeviceDescription(DeviceIdentity Identity, ProfileInfo? Profile, int ParameterCount, object? Parameters,
        string? Skill, string[] Notes);
    /// <summary>A raw parameter of a device in a rack chain (index, name, range, value).</summary>
    public sealed record RawParam(int Index, string Name, float Min, float Max, float Value);
    public sealed record DeviceState(DeviceIdentity Identity, object? Readouts, bool Live, string Summary, string Reading,
        Dictionary<int, string>? Texts, object? Parameters);
    public sealed record RawEdit(
        [property: Description("Parameter index, as describe_device lists it")] int? Index = null,
        [property: Description("Instead of index: a built-in instrument's stable parameter id, or a plug-in control name its adapter profile verifies")] string? Id = null,
        [property: Description("In the parameter's own min..max (normalized 0..1 for hosted plug-ins)")] float Value = 0);

    private Task<ResolvedDevice> ResolveAsync(DeviceRef device) => Read(() => DeviceResolver.Resolve(tracks, device));

    [McpServerTool(Name = "describe_device"), ToolSafety(Safety.Read), Description(
        "Describe any device — a built-in effect, MIDI effect, instrument, a device in a rack chain or a hosted plug-in: its identity; "
        + "for built-ins with a profile, the values you can set in units (set_device_params values), its indexed parts (an EQ band, an Arp "
        + "step: set_device_params part + partIndex), the readouts get_device_state returns and its named actions (run_device_action); "
        + "and its raw parameters (index, name, range, value; plug-ins also id, display text and category) with parameterCount, the "
        + "total. Plug-ins page: group filters by category before offset / limit (1..256, default 64); ask for the next page with offset. "
        + "skill names the skill for this device (get_skill: how to use it, its text ids and numbered commands).")]
    public async Task<DeviceDescription> DescribeDevice(DeviceRef device, string? group = null, int offset = 0, int? limit = null)
    {
        var d = await ResolveAsync(device);
        if (d.RawScope == "plugin") limit ??= PluginPage;
        var raw = await RawGetAsync(d, group, offset, limit);
        int count = await Read(() => DeviceParameters.For(tracks, device)?.Count ?? 0);
        var notes = new List<string>();
        if (d.Identity.Plugin is not null && count == 0) notes.Add("The plug-in has no parameters yet: it may still be loading.");
        if (d.RawScope == "plugin" && raw is Array page && offset + page.Length < count && group is null)
            notes.Add($"Parameters {offset}..{offset + page.Length - 1} of {count}: pass offset {offset + page.Length} for more.");
        if (d.Ref.Rack is not null) notes.Add("Devices in a rack chain are described by their raw parameters.");
        string? skill = SkillFor(d, notes);
        return new(d.Identity, Info(d.Profile), count, raw, skill, [.. notes]);
    }

    // The skill in effect for the device (FR-015), with a note when it no longer fits the device installed:
    // an installed skill written for another profile version, or names the profile no longer has.
    private string? SkillFor(ResolvedDevice d, List<string> notes)
    {
        var library = SkillTools.Library(services);
        Skill? skill;
        if (d.Identity.Plugin is { } plugin)
            skill = library.List("plugin").FirstOrDefault(s => s.Targets.Plugin is { } t && SkillLibrary.PluginMatches(t, plugin.Id));
        else if (d.Identity.Kind is { } kind)
        {
            string family = d.Family.ToString().ToLowerInvariant();
            skill = library.ForDevice(family, kind);
            if (library.OutdatedForDevice(family, kind) is { } old)
                notes.Add($"The installed skill {old.Id} {old.Version} was written for profile version {old.Targets.Device!.Version}; "
                    + $"the built-in one is used instead.");
        }
        else return null;
        if (skill is not null && SkillTools.OutdatedNames(skill) is { Count: > 0 } missing)
            notes.Add($"Skill {skill.Id} uses names this device no longer has: {string.Join(", ", missing)}.");
        return skill?.Id;
    }

    // A plug-in can have thousands of parameters: describe_device pages them unless asked for a range.
    private const int PluginPage = 64;

    [McpServerTool(Name = "get_device_state"), ToolSafety(Safety.Read), Description(
        "Read a device now: its profile's readouts in units (the same fields the per-device read tools returned; options = the "
        + "profile's readOptions, e.g. Mosaic includeZones, Twin part), whether audio is running (live meters move only then), a built-in "
        + "effect's one-line summary (text id 0) and live reading (id 1), any other text ids asked for in text (the device's skill "
        + "lists them: 2 = what each parameter value means), and with raw = true its raw parameter values.")]
    public async Task<DeviceState> GetDeviceState(DeviceRef device, bool raw = false, int[]? text = null,
        Dictionary<string, JsonElement>? options = null)
    {
        var d = await ResolveAsync(device);
        if (options is { Count: > 0 } && d.Profile is null) throw new ArgumentException("options: this device has no profile to read with options");
        object? readouts = d.Profile is { } p ? await DeviceProfiles.InvokeAsync(services, p.ReadMethod, d.Address, options) : null;
        var (summary, reading, texts, live) = await Read(() =>
        {
            var chain = tracks.FindById(d.Ref.Track)?.Devices;
            bool audioBuiltin = d.Ref.Rack is null && d.Family == ProfileFamily.Audio && d.Identity.Plugin is null && chain is not null;
            if (text is { Length: > 0 } && !audioBuiltin) throw new ArgumentException("text: text ids exist only on built-in audio effects");
            return (audioBuiltin ? chain!.GetAudioEffectText(d.Ref.Index, 0) : "",
                audioBuiltin ? chain!.GetAudioEffectText(d.Ref.Index, 1) : "",
                text is { Length: > 0 } ? text.Distinct().ToDictionary(id => id, id => chain!.GetAudioEffectText(d.Ref.Index, id)) : null,
                transport.IsPlaying);
        });
        return new(d.Identity, readouts, live, summary, reading, texts, raw ? await RawGetAsync(d, null, 0, null) : null);
    }

    [McpServerTool(Name = "set_device_params"), ToolSafety(Safety.Change), Description(
        "Change a device in one undo step, all or nothing: values = an object of the profile's value names → value in units (see "
        + "describe_device values; the same arguments the per-device set tools took); part + partIndex + values = one indexed part (an EQ "
        + "band, an Arp step) in the part's own numbering; raw = [{index or id, value}] for raw parameters (any device, plug-ins included). "
        + "Edits are recorded like hand edits. If any name, type or value is wrong nothing changes and every problem is listed. Returns "
        + "the device state as read back.")]
    public async Task<DeviceState> SetDeviceParams(DeviceRef device, Dictionary<string, JsonElement>? values = null,
        [Description("A part name from describe_device parts")] string? part = null,
        [Description("Which part, in its own numbering (e.g. band 1..8, or a lane name)")] JsonElement? partIndex = null,
        RawEdit[]? raw = null)
    {
        var d = await ResolveAsync(device);
        // The values as they are now: checks raw edits, and puts the device back if a write fails. Cancelling
        // the undo group alone is not enough when a script's own group encloses this call.
        var (parameters, before) = await Read(() => DeviceParameters.For(tracks, device) is { } p ? (p, p.Snapshot()) : (null, []));
        var steps = Plan(d, values, part, partIndex, raw, parameters);
        // The writes reach the device by its address: each one first checks that the device there is still
        // the one that was checked and snapshotted, so a device moved or replaced meanwhile is never written
        // or "put back".
        ulong identity = parameters?.Identity ?? 0;
        bool Same() => DeviceParameters.For(tracks, device) is { } now ? now.Identity == identity : parameters is null;
        await _ui.InvokeAsync(history.BeginGroup);
        try
        {
            foreach (var step in steps)
            {
                if (!await Read(Same)) throw new InvalidOperationException("Stopped: the device at this address changed during the call.");
                await step();
            }
        }
        catch
        {
            await _ui.InvokeAsync(() =>
            {
                history.CancelGroup();
                if (Same() && DeviceParameters.For(tracks, device) is { } now) now.Restore(before);
                _redraw.Refresh();
            });
            throw;
        }
        await _ui.InvokeAsync(history.EndGroup);
        // Devices without a profile (hosted plug-ins, rack chain devices) answer with their raw values.
        return await GetDeviceState(device, raw: d.Profile is null);
    }

    [McpServerTool(Name = "run_device_action"), ToolSafety(Safety.Change), Description(
        "Run a device command: action = a name from describe_device actions (e.g. \"match\" on Nota Level, \"restart\" on Nota Arp); "
        + "or, for a built-in audio effect, id = a numbered command from the device's skill with intArg / floatArg (reset meters, "
        + "restart an LFO, clear a buffer). Returns the action's result, or the device state.")]
    public async Task<object?> RunDeviceAction(DeviceRef device, string? action = null, int? id = null, int intArg = 0, float floatArg = 0)
    {
        if ((action is null) == (id is null)) throw new ArgumentException("Supply exactly one of action and id.");
        var d = await ResolveAsync(device);
        if (action is not null)
        {
            var found = d.Profile?.Actions.FirstOrDefault(a => a.Action.Name.Equals(action, StringComparison.OrdinalIgnoreCase));
            if (found?.Method is not { } method)
                throw new ArgumentException($"action: {d.Identity.Name} has no action \"{action}\" (see describe_device actions)");
            return await DeviceProfiles.InvokeAsync(services, method, d.Address, null) ?? await GetDeviceState(device);
        }
        if (d.Ref.Rack is not null || d.Family != ProfileFamily.Audio || d.Identity.Plugin is not null || DeviceProfiles.Raw("audio")?.Action is not { } command)
            throw new ArgumentException("id: numbered commands exist only on built-in audio effects");
        var args = new Dictionary<string, object?>(d.Address) { ["id"] = id, ["intArg"] = intArg, ["floatArg"] = floatArg };
        await DeviceProfiles.InvokeAsync(services, command, args, null);
        return await GetDeviceState(device);
    }

    private static ProfileInfo? Info(DeviceProfile? p) => p is null ? null :
        new(p.Slug, p.Version, p.Guide, p.SetGuide, p.Values, p.PartSpecs, p.Readouts, p.ReadOptions, p.ActionSpecs);

    private async Task<object?> RawGetAsync(ResolvedDevice d, string? group, int offset, int? limit)
    {
        if (d.RawScope == "target")
            return await Read(() => DeviceParameters.For(tracks, d.Ref) is not { } p ? null : (object)Enumerable.Range(0, p.Count)
                .Select(i => new RawParam(i, p.Name(i), p.Range(i).Min, p.Range(i).Max, p.Get(i))).ToArray());
        if (DeviceProfiles.Raw(d.RawScope)?.Get is not { } get) return null;
        var args = new Dictionary<string, object?>(d.Address);
        var options = new Dictionary<string, JsonElement>();
        if (d.RawScope == "plugin")
        {
            if (group is not null) options["category"] = JsonSerializer.SerializeToElement(group);
            options["offset"] = JsonSerializer.SerializeToElement(offset);
            if (limit is not null) options["limit"] = JsonSerializer.SerializeToElement(limit);
            options["details"] = JsonSerializer.SerializeToElement(true);
        }
        return await DeviceProfiles.InvokeAsync(services, get, args, options);
    }

    // Everything is checked before the first write; the writes then run in one undo group.
    private List<Func<Task>> Plan(ResolvedDevice d, Dictionary<string, JsonElement>? values, string? part, JsonElement? partIndex, RawEdit[]? raw,
        DeviceParameters? known)
    {
        var steps = new List<Func<Task>>();
        var errors = new List<string>();
        if (values is null && part is null && raw is null) errors.Add("values, part or raw: nothing to change");
        if (part is not null)
        {
            var found = d.Profile?.Parts.FirstOrDefault(p => p.Part.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (found?.Method is not { } method) errors.Add($"part: {d.Identity.Name} has no part \"{part}\" (see describe_device parts)");
            else if (partIndex is not { } pi) errors.Add("partIndex: required with part");
            else
            {
                var p = found.Value.Part;
                var indexType = method.GetParameters().First(x => x.Name == p.IndexParameter).ParameterType;
                object? index = null;
                try { index = pi.Deserialize(indexType); } catch (JsonException) { errors.Add($"partIndex: expected {DeviceProfiles.JsonType(indexType)}"); }
                var address = new Dictionary<string, object?>(d.Address) { [p.IndexParameter] = index };
                var partValues = values ?? [];
                steps.Add(() => Apply(method, address, partValues, p.IndexParameter));
            }
        }
        else if (values is not null)
        {
            if (d.Profile?.SetMethod is not { } set)
                errors.Add($"values: {d.Identity.Name} has no values in units; use raw (see describe_device parameters)");
            else steps.Add(() => Apply(set, d.Address, values, null));
        }
        foreach (var (edit, i) in (raw ?? []).Select((e, i) => (e, i)))
        {
            var access = DeviceProfiles.Raw(d.RawScope);
            if ((edit.Index is null) == (edit.Id is null)) { errors.Add($"raw[{i}]: give exactly one of index and id"); continue; }
            if (edit.Id is { } given && string.IsNullOrWhiteSpace(given)) { errors.Add($"raw[{i}].id: must not be empty"); continue; }
            if (!float.IsFinite(edit.Value)) { errors.Add($"raw[{i}].value: must be a number"); continue; }
            var args = new Dictionary<string, object?>(d.Address);
            System.Reflection.MethodInfo? method;
            // A stable id (built-in instruments, hosted plug-ins) is looked up in the live parameter list, so it
            // gets the same checks as an index; a plug-in may also name a control its adapter profile verifies.
            int? byId = edit.Id is { } id && known?.IndexOfId(id) is >= 0 and var found ? found : null;
            if ((edit.Index ?? byId) is { } index)
            {
                if (known is null || index < 0 || index >= known.Count)
                { errors.Add($"raw[{i}].index: {d.Identity.Name} has no parameter {index}"); continue; }
                var range = known.Range(index);
                if (edit.Value < range.Min - 1e-6f || edit.Value > range.Max + 1e-6f)
                { errors.Add($"raw[{i}].value: {edit.Value} is outside {range.Min}..{range.Max} ({edit.Id ?? $"index {index}"})"); continue; }
                if (d.RawScope == "target")
                {
                    var target = d.Ref;
                    float value = edit.Value;
                    int at = i;
                    steps.Add(() => Mutate(() =>
                    {
                        if (DeviceParameters.For(tracks, target)?.Set(index, value) != true)
                            throw new ArgumentException($"raw[{at}]: the device in the rack chain changed");
                    }));
                    continue;
                }
                method = access?.Set;
                args["paramIndex"] = index; args["param"] = index;
            }
            else if (d.RawScope == "plugin")
            {
                if (edit.Value < 0 || edit.Value > 1) { errors.Add($"raw[{i}].value: {edit.Value} is outside 0..1 ({edit.Id})"); continue; }
                method = access?.Set; args["control"] = edit.Id;
            }
            else { errors.Add($"raw[{i}].id: {d.Identity.Name} has no parameter id '{edit.Id}'"); continue; }
            args["value"] = edit.Value;
            if (method is null) { errors.Add($"raw[{i}]: {(edit.Id is null ? "index" : "id")} edits are not available on this device"); continue; }
            string what = edit.Id ?? $"index {edit.Index}";
            steps.Add(async () =>
            {
                if (await DeviceProfiles.InvokeAsync(services, method, args, null) is false)
                    throw new ArgumentException($"raw[{i}]: {d.Identity.Name} has no parameter {what}");
            });
        }
        if (errors.Count > 0) throw new ArgumentException("Nothing changed. " + string.Join("; ", errors));
        return steps;
    }

    // Some unit setters (Keys, Pendulum, Sampler, Mosaic) report a value they cannot use as "error …"
    // text after writing the rest: that is a failure here, so the call is put back as a whole.
    private async Task Apply(System.Reflection.MethodInfo method, IReadOnlyDictionary<string, object?> address,
        IReadOnlyDictionary<string, JsonElement> values, string? partIndex)
    {
        var result = await DeviceProfiles.InvokeAsync(services, method, address, values, partIndex);
        if (result is string text && text.StartsWith("error", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Nothing changed. " + text);
    }
}
