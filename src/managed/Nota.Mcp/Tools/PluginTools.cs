// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — hosted AU/VST3 plugins: browse the scanned catalog, add a plugin as a track
// instrument or an insert effect, open/close its native editor, and read/write its parameters and
// opaque state. Plugin parameters use the same normalized 0..1 model as built-ins, addressed by
// (trackId, deviceIndex): deviceIndex -1 = the track's instrument, >= 0 = an insert device.

using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class PluginTools(TrackCollection tracks, Mixer mixer, EditHistory history, IEngineDispatch dispatch,
                                IArrangementRefresh refresh, IPluginCatalog catalog,
                                ISettingsService? settings = null, PluginAvailability? availability = null)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    private readonly IPluginCatalog _cat = catalog;
    private readonly PluginAvailability _availability = availability ?? new(catalog, settings);

    private DeviceChain? Devices(int trackId) => tracks.FindById(trackId)?.Devices;

    // Recorded for "Add track ▸ Recent" (spec 034), like an add from the browser.
    private void RecordRecent(int catalogIndex, int trackId)
    {
        if (settings is null || _cat.Id(catalogIndex) is not { Length: > 0 } id) return;
        RecentInstruments.RecordAndSave(settings, RecentInstrument.Plugin(id, Devices(trackId)?.GetAudioEffectName(-1) ?? ""));
    }

    public sealed record PluginEntry(int Index, string Id, string Description);
    public sealed record Param(int Index, string Id, string Name, float Value)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ParamDetails? Details { get; init; }
    }
    public sealed record ParamDetails(string Category, string Display, bool NamedEdit);

    [McpServerTool(Name = "list_plugins"), ToolSafety(Safety.Read), Description(
        "List the enabled scanned plugins (catalog index, stable id, description \"Name | Format | inst|fx | Vendor | Category\"). "
        + "Use the index with add_plugin_instrument / add_plugin_effect.")]
    public Task<PluginEntry[]> ListPlugins() => Read(() => _availability.Entries()
        .Select(entry =>
        {
            string kind = entry.IsInstrument ? "inst" : "fx";
            string vendor = entry.Vendor.Length == 0 ? "?" : entry.Vendor;
            return new PluginEntry(entry.Index, entry.Id,
                $"{entry.Name} | {entry.Format} | {kind} | {vendor} | {entry.Category.Replace('|', '/')}");
        }).ToArray());

    [McpServerTool(Name = "find_plugin"), ToolSafety(Safety.Read), Description("Find a plugin's catalog index by its stable id (-1 if not installed).")]
    public Task<int> FindPlugin(string identifier) => Read(() => _cat.IndexOfId(identifier));

    [McpServerTool(Name = "add_plugin_instrument"), ToolSafety(Safety.Change), Description("Add a new track whose instrument is the hosted plugin at the given catalog index. Returns the track id (0 on failure).")]
    public Task<int> AddPluginInstrument(int catalogIndex) => Mutate(() =>
    {
        if (!_availability.CanInsert(catalogIndex)) return 0;
        try
        {
            int t = tracks.AddPluginInstrument(catalogIndex).Id;
            if (t > 0) RecordRecent(catalogIndex, t);
            return t;
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    });

    [McpServerTool(Name = "set_track_instrument_plugin"), ToolSafety(Safety.Change), Description("Replace a track's instrument with the hosted plugin at the given catalog index.")]
    public Task SetTrackInstrumentPlugin(int trackId, int catalogIndex) => Mutate(() =>
    {
        if (!_availability.CanInsert(catalogIndex) || Devices(trackId) is not { } devices) return;
        devices.SetInstrumentPlugin(catalogIndex);
        RecordRecent(catalogIndex, trackId);
    });

    [McpServerTool(Name = "add_plugin_effect"), ToolSafety(Safety.Change), Description("Add a hosted plugin as an insert effect on a track. Returns the new device index (-1 on failure).")]
    public Task<int> AddPluginEffect(int trackId, int catalogIndex)
        => Mutate(() => _availability.CanInsert(catalogIndex) ? Devices(trackId)?.AddAudioPluginIndex(catalogIndex) ?? -1 : -1);

    [McpServerTool(Name = "open_plugin_editor"), ToolSafety(Safety.Change), Description("Open the plugin's native editor window (deviceIndex -1 = the track instrument).")]
    public Task OpenPluginEditor(int trackId, int deviceIndex) => Mutate(() => Devices(trackId)?.OpenPluginEditor(deviceIndex));

    [McpServerTool(Name = "close_plugin_editor"), ToolSafety(Safety.Change), Description("Close the plugin's native editor window (deviceIndex -1 = the track instrument).")]
    public Task ClosePluginEditor(int trackId, int deviceIndex) => Mutate(() => Devices(trackId)?.ClosePluginEditor(deviceIndex));

    [McpServerTool(Name = "get_plugin_params"), ToolSafety(Safety.Read), Description(
        "List a hosted plugin's parameters (index, stable id, name, normalized value 0..1). "
        + "deviceIndex -1 = instrument, >= 0 = insert. details adds display, category and named edit support. "
        + "Filter by category before paging (offset from zero, limit 1..256).")]
    public Task<Param[]> GetPluginParams(int trackId, int deviceIndex, string? category = null,
        int offset = 0, int? limit = null, bool details = false) => Read<Param[]>(() =>
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        if (limit is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(limit));
        if (Devices(trackId) is not { } devices) return [];
        int pc = devices.GetPluginParameterCount(deviceIndex);
        var profile = details || category != null ? Profile(devices, deviceIndex) : null;
        return ReadParameters(profile, pc, category, offset, limit, details,
            i => devices.GetPluginParameterId(deviceIndex, i), i => devices.GetPluginParameterName(deviceIndex, i),
            i => devices.GetPluginParameter(deviceIndex, i), i => devices.GetPluginParameterText(deviceIndex, i));
    });

    internal static Param[] ReadParameters(PluginProfile? profile, int pc, string? category, int offset, int? limit,
        bool details, Func<int, string> idAt, Func<int, string> nameAt, Func<int, float> valueAt, Func<int, string> textAt)
    {
        // Check uniqueness before filtering and paging. Plain index reads need no scan.
        var ids = details && profile != null ? Enumerable.Range(0, pc).Select(idAt).ToArray() : null;
        var indices = ids is null ? null : PluginProfile.IndexParameters(pc, i => ids[i]);
        List<Param> result = [];
        int skipped = 0;
        for (int i = category is null ? offset : 0; i < pc && result.Count < (limit ?? pc); i++)
        {
            string id = ids is null ? idAt(i) : ids[i];
            string name = nameAt(i);
            var control = profile?.Find(id, name);
            string group = control?.Category ?? "other";
            if (category != null)
            {
                if (!group.Equals(category, StringComparison.OrdinalIgnoreCase)) continue;
                if (skipped++ < offset) continue;
            }
            result.Add(new(i, id, name, valueAt(i))
            {
                Details = details ? new(group, textAt(i), control != null && indices?.GetValueOrDefault(id, -1) == i) : null
            });
        }
        return result.ToArray();
    }

    private static PluginProfile? Profile(DeviceChain devices, int index) =>
        index == -1 ? PluginProfiles.Match(devices.InstrumentPluginId) : null;

    public Task SetPluginParam(int trackId, int deviceIndex, int paramIndex, float value) =>
        SetParameter(trackId, deviceIndex, value, paramIndex);

    [McpServerTool(Name = "set_plugin_param"), ToolSafety(Safety.Change), Description(
        "Set a hosted plugin parameter (deviceIndex -1 = instrument). Supply either paramIndex or an exact "
        + "control name with namedEdit support from get_plugin_params.")]
    public async Task SetParameter(int trackId, int deviceIndex, [Description("Normalized 0..1")] float value,
        int? paramIndex = null, string? control = null)
    {
        if ((paramIndex is null) == (control is null))
            throw new ArgumentException("Supply exactly one of paramIndex and control.");
        if (!float.IsFinite(value) || (control != null && (value < 0 || value > 1)))
            throw new ArgumentOutOfRangeException(nameof(value));
        var (track, identity) = await Read(() =>
        {
            var target = tracks.FindById(trackId);
            return (target, target is null ? 0 : PluginIdentity(target.Devices, deviceIndex));
        });
        if (track is null || identity <= 0)
        {
            if (control != null) throw new InvalidOperationException("No plug-in in the requested slot.");
            return;
        }
        await WaitForPluginLoadsAsync(() => tracks.WaitForPluginLoads(0));   // a plug-in just inserted may still be loading (specs/113)
        await Mutate(() =>
        {
            if (!track.IsAvailable || PluginIdentity(track.Devices, deviceIndex) != identity)
                throw new InvalidOperationException("The plug-in changed while waiting for it to load.");
            var devices = track.Devices;
            int index = paramIndex ?? (Profile(devices, deviceIndex)
                ?? throw new InvalidOperationException("No named controls for this plug-in."))
                .Resolve(control!, devices.GetPluginParameterCount(deviceIndex),
                    i => devices.GetPluginParameterId(deviceIndex, i), i => devices.GetPluginParameterName(deviceIndex, i));
            PlugParam(tracks, mixer, trackId, deviceIndex, index, Math.Clamp(value, 0f, 1f));
        });
    }

    private static long PluginIdentity(DeviceChain devices, int index) =>
        index < 0 ? devices.InstrumentId : devices.GetAudioEffectId(index);

    [McpServerTool(Name = "get_plugin_state"), ToolSafety(Safety.Read), Description("Get a hosted plugin's opaque state as base64 (deviceIndex -1 = the track instrument). Round-trips with set_plugin_state.")]
    public Task<string> GetPluginState(int trackId, int deviceIndex)
        => Read(() => Convert.ToBase64String(Devices(trackId)?.GetPluginState(deviceIndex) ?? Array.Empty<byte>()));

    [McpServerTool(Name = "set_plugin_state"), ToolSafety(Safety.Change), Description("Restore a hosted plugin's opaque state from base64 (from get_plugin_state).")]
    public Task SetPluginState(int trackId, int deviceIndex, string base64State)
        => Mutate(() => Devices(trackId)?.SetPluginState(deviceIndex, Convert.FromBase64String(base64State)));
}
