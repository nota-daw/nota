// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>A saved device/instrument preset on disk, described for the browser
/// without exposing the on-disk DTO. BuiltinKind is -1 and PluginId set for a plug-in's.</summary>
public readonly record struct PresetInfo(string Path, string DisplayName, string Type, string DeviceName = "",
    int BuiltinKind = -1, string PluginId = "");

/// <summary>Lists saved presets from the app presets folder (M7-4c).</summary>
public interface IPresetLibrary
{
    IReadOnlyList<PresetInfo> List(string folder);
}
