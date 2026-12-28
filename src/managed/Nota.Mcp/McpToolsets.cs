// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Mcp.Tools;

namespace Nota.Mcp;

/// <summary>Static selection for a single external MCP server. The default is unrestricted.</summary>
internal sealed class McpToolsets
{
    private static readonly Dictionary<string, Type[]> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["core"] = [typeof(TransportTools)],
        ["project"] = [typeof(ProjectTools), typeof(HistoryTools)],
        ["arrangement"] = [typeof(TrackTools), typeof(MidiTools), typeof(AutomationTools)],
        ["session"] = [typeof(SessionTools)],
        ["mixer"] = [typeof(MixerTools)],
        ["devices"] = [typeof(DeviceInterfaceTools), typeof(DeviceTools), typeof(EffectRackTools), typeof(MidiFxTools), typeof(MidiRackTools)],
        ["instruments"] = [typeof(InstrumentTools), typeof(DrumKitTools), typeof(MosaicTools),
            typeof(RackTools), typeof(RhythmTools), typeof(SampleTools), typeof(TwinTools)],
        ["library"] = [typeof(PresetTools), typeof(SampleLibraryTools)],
        ["plugins"] = [typeof(PluginTools)],
        ["skills"] = [typeof(SkillTools), typeof(DownloadTools)],
        ["controllers"] = [typeof(ControllerTools), typeof(MidiControlTools)],
        ["export"] = [typeof(ExportTools)],
        ["ai"] = [typeof(AiTools), typeof(GenerateTools)],
        ["settings"] = [typeof(SettingsTools), typeof(ThemeTools)],
        ["scripting"] = [typeof(ScriptTools), typeof(CustomDeviceTools)]
    };

    private readonly HashSet<string> _groups = new(StringComparer.OrdinalIgnoreCase) { "core" };
    private McpToolsets() { }

    /// <summary>Null means the complete feature-gated catalog. Reject invalid selections before binding.</summary>
    public static McpToolsets? FromArguments(IEnumerable<string> arguments)
    {
        const string flag = "--mcp-toolsets";
        var options = arguments.Where(a => a == flag || a.StartsWith(flag + "=", StringComparison.Ordinal)).ToArray();
        if (options.Length == 0) return null;
        if (options.Length != 1 || options[0] == flag)
            throw new ArgumentException($"Specify {flag}=core,mixer once.");
        var value = options[0][(flag.Length + 1)..].Trim();
        if (value.Equals("all", StringComparison.OrdinalIgnoreCase)) return null;
        var selection = new McpToolsets();
        foreach (var name in value.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!Groups.ContainsKey(name))
                throw new ArgumentException($"Unknown MCP toolset '{name}'. Choose all or {string.Join(", ", Groups.Keys)}.");
            selection._groups.Add(name);
        }
        return selection;
    }

    internal bool IncludesUserTools => _groups.Contains("scripting");

    internal HashSet<string> EnabledNames()
    {
        var types = _groups.SelectMany(group => Groups[group]).ToHashSet();
        bool Include(string name, Type type) => name switch
        {
            "get_overview" or "undo" or "redo" => true,
            "set_master_volume" or "set_master_pan" or
            "set_track_volume" or "set_track_pan" or "set_track_mute" or "set_track_solo" or
                "set_track_arm" or "set_send" or "add_return_track" => _groups.Contains("mixer"),
            // The one device interface (specs/143) serves effects, instruments and plug-ins alike.
            "describe_device" or "get_device_state" or "set_device_params" or "run_device_action" =>
                _groups.Contains("devices") || _groups.Contains("instruments") || _groups.Contains("plugins"),
            // describe_device names a device's skill, so the skills come with the devices.
            "list_skills" or "search_skills" or "get_skill" =>
                _groups.Contains("skills") || _groups.Contains("devices") || _groups.Contains("instruments") || _groups.Contains("plugins"),
            // Downloads cover skills, plug-ins and sample packs.
            "list_downloads" or "install_downloads" or "remove_downloads" =>
                _groups.Contains("skills") || _groups.Contains("plugins") || _groups.Contains("library"),
            _ => types.Contains(type)
        };
        return ToolSafety.Methods().Where(t => Include(t.Name, t.Method.DeclaringType!))
            .Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
    }
}
