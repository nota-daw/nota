// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Server;
using Nota.Application;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class Serum2Tools(IAudioEngine engine, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : EngineTools(engine, dispatch, refresh)
{
    private const int Instrument = -1;
    private const string SerumPrefix = "VST3-Serum 2-";
    private const string InstrumentClass = "-c441d38e";
    private static readonly string[] Categories =
        ["oscillators", "filters", "envelopes", "lfos", "modulation", "effects", "macros", "global"];

    private static readonly Dictionary<string, string> Editable = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A Enable"] = "1000000", ["A Level"] = "1000001", ["A WT Pos"] = "1000039",
        ["B Enable"] = "1001000", ["B Level"] = "1001001", ["B WT Pos"] = "1001039",
        ["C Enable"] = "1002000", ["C Level"] = "1002001", ["C WT Pos"] = "1002039",
        ["Sub Enable"] = "1004000", ["Sub Level"] = "1004001", ["Sub Shape"] = "1004033",
        ["Filter 1 Freq"] = "2000003", ["Filter 2 Freq"] = "2001003",
        ["Env 1 Attack"] = "3000000", ["Env 1 Decay"] = "3000002",
        ["Env 1 Sustain"] = "3000003", ["Env 1 Release"] = "3000004",
        ["LFO 1 Rate"] = "4000000",
        ["Macro 1"] = "7000000", ["Macro 2"] = "7001000", ["Macro 3"] = "7002000", ["Macro 4"] = "7003000",
        ["Macro 5"] = "7004000", ["Macro 6"] = "7005000", ["Macro 7"] = "7006000", ["Macro 8"] = "7007000",
        ["Porta Time"] = "3", ["Mono Toggle"] = "10", ["Legato"] = "11",
    };

    public sealed record Instance(int TrackId, string TrackName, string PluginId, string Status);
    public sealed record Control(string Id, string Name, string Category, float Value, string? DisplayValue,
        float DefaultValue, int? OptionCount, string[]? Options, bool Editable);
    public sealed record PatchPage(int TrackId, string PluginId, int Total, int? NextOffset, Control[] Controls);
    public sealed record EditResult(float PreviousValue, float RequestedValue, bool MatchedRequestedValue, Control Control);

    [McpServerTool(Name = "find_serum2_instruments"), Description(
        "Find Serum 2 VST3 instrument instances in the current project. Reports load or unsupported identity status. Serum 2 FX is excluded.")]
    public Task<Instance[]> Find() => Read(() =>
    {
        var found = new List<Instance>();
        for (int i = 0; i < E.TrackCount; i++)
        {
            if (!E.TryGetTrackInfo(i, out var track)) continue;
            string id = E.TrackInstrumentPluginId(track.Id);
            if (!IsSerumCandidate(id)) continue;
            string status = IsSupportedIdentity(id)
                ? E.DevicePluginLoadState(track.Id, Instrument).ToString().ToLowerInvariant()
                : "unsupported_identity";
            found.Add(new Instance(track.Id, E.GetTrackName(track.Id), id, status));
        }
        return found.ToArray();
    });

    [McpServerTool(Name = "inspect_serum2_patch"), Description(
        "Read a page of live Serum 2 controls without editing the patch. Categories are oscillators, filters, envelopes, lfos, modulation, effects, macros and global. Use nextOffset to continue. Values are normalized 0..1, with formatted and discrete metadata where available.")]
    public Task<PatchPage> Inspect(int trackId, string? category = null, int offset = 0, int limit = 64) => Read(() =>
    {
        string pluginId = RequireSerum(trackId);
        string? filter = category?.Trim().ToLowerInvariant();
        if (filter is not null && !Categories.Contains(filter))
            throw new ArgumentException("Unknown Serum 2 category.", nameof(category));
        if (offset < 0 || limit is < 1 or > 128)
            throw new ArgumentException("Use an offset of at least zero and a limit from 1 to 128.");

        var page = new List<Control>(limit);
        int total = 0;
        int count = E.PluginParamCount(trackId, Instrument);
        for (int i = 0; i < count; i++)
        {
            string id = E.PluginParamId(trackId, Instrument, i);
            string name = E.PluginParamName(trackId, Instrument, i);
            string group = Category(id, name);
            if (filter is not null && group != filter) continue;
            if (total++ >= offset && page.Count < limit)
                page.Add(Describe(trackId, i, id, name, group));
        }

        int? next = page.Count > 0 && offset + page.Count < total ? offset + page.Count : null;
        return new PatchPage(trackId, pluginId, total, next, page.ToArray());
    });

    [McpServerTool(Name = "set_serum2_control"), Description(
        "Set one supported Serum 2 instrument control by its name from inspect_serum2_patch. Supply a normalized 0..1 value. The edit is undoable and returns the actual value read back.")]
    public async Task<EditResult> SetControl(int trackId, string control, float value)
    {
        if (!float.IsFinite(value) || value is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(value), "Use a finite normalized value from 0 to 1.");
        if (!Editable.TryGetValue(control.Trim(), out var expectedId))
            throw new ArgumentException("This control is outside the verified Serum 2 edit set.", nameof(control));

        await SettlePluginLoadsAsync();
        return await Mutate(() =>
        {
            RequireSerum(trackId);
            int index = -1;
            int count = E.PluginParamCount(trackId, Instrument);
            for (int i = 0; i < count; i++)
            {
                if (E.PluginParamId(trackId, Instrument, i) != expectedId) continue;
                if (index >= 0)
                    throw new InvalidOperationException("The live Serum 2 instance reports a duplicate parameter ID.");
                index = i;
            }

            string name = index >= 0 ? E.PluginParamName(trackId, Instrument, index) : "";
            if (!Editable.TryGetValue(name, out var validatedId) || validatedId != expectedId)
                throw new InvalidOperationException("The live Serum 2 parameter mapping differs from the verified version.");

            float before = E.PluginParamGet(trackId, Instrument, index);
            if (before != value) PlugParam(trackId, Instrument, index, value);
            var actual = Describe(trackId, index, expectedId, name, Category(expectedId, name));
            return new EditResult(before, value, Math.Abs(actual.Value - value) <= 0.0001f, actual);
        });
    }

    private string RequireSerum(int trackId)
    {
        if (IndexOfTrack(trackId) < 0)
            throw new InvalidOperationException("The requested track is absent from the current project.");
        string id = E.TrackInstrumentPluginId(trackId);
        if (!IsSupportedIdentity(id))
            throw new InvalidOperationException(IsSerumCandidate(id)
                ? "This Serum 2 VST3 identity is unfamiliar to the adapter."
                : "The track's instrument is not Serum 2 VST3.");
        RequireLoaded(trackId, Instrument);
        if (E.PluginParamCount(trackId, Instrument) == 0)
            throw new InvalidOperationException("The loaded Serum 2 instrument reports no parameters.");
        return id;
    }

    private Control Describe(int trackId, int index, string id, string name, string category)
    {
        int options = E.PluginParamSteps(trackId, Instrument, index);
        // An unexpectedly large host list should not dominate an MCP response.
        string[]? labels = options is > 1 and <= 128
            ? Enumerable.Range(0, options).Select(i => E.PluginParamStepText(trackId, Instrument, index, i)).ToArray()
            : null;
        if (labels is not null && labels.All(string.IsNullOrWhiteSpace)) labels = null;
        string text = E.PluginParamText(trackId, Instrument, index);
        return new Control(id, name, category, E.PluginParamGet(trackId, Instrument, index),
            string.IsNullOrWhiteSpace(text) ? null : text, E.PluginParamDefault(trackId, Instrument, index),
            options > 1 ? options : null, labels, Editable.TryGetValue(name, out var verified) && id == verified);
    }

    private static bool IsSerumCandidate(string id) => id.StartsWith(SerumPrefix, StringComparison.Ordinal);

    private static bool IsSupportedIdentity(string id)
        // JUCE includes a path hash between the plugin name and the VST3 class suffix.
        => IsSerumCandidate(id) && id.Length > SerumPrefix.Length + InstrumentClass.Length
            && id.EndsWith(InstrumentClass, StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(id.AsSpan(SerumPrefix.Length, id.Length - SerumPrefix.Length - InstrumentClass.Length),
                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);

    private static string Category(string id, string name)
    {
        if (name.StartsWith("FX ", StringComparison.Ordinal)) return "effects";
        if (name.StartsWith("CC", StringComparison.Ordinal) || name.Contains('>') ||
            name.StartsWith("Mod ", StringComparison.Ordinal) || name is "Pitch Bend" or "Aftertouch" or "Mod Wheel")
            return "modulation";

        return int.TryParse(id, out int parameter) ? (parameter / 1_000_000) switch
        {
            1 => "oscillators",
            2 => "filters",
            3 => "envelopes",
            4 => "lfos",
            6 or 9 or 15 => "modulation",
            7 => "macros",
            17 => "effects",
            _ => "global",
        } : "global";
    }
}
