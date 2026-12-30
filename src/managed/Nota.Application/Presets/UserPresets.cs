// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The user's side of the preset panel (specs/159): their saved presets for one device, applying
// one in place, and their favorites, which are kept with the browser's.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Presets;

public sealed class UserPresets(IPresetLibrary library, IPresetStore store, IBrowserLibrary favorites, ISettingsService settings)
{
    private const string KeyPrefix = "preset:";

    public IPresetStore Store => store;

    /// <summary>The favorite key of a preset that ships with Nota or in a pack.</summary>
    public static string FactoryKey(string id) => KeyPrefix + id;

    /// <summary>The saved presets made for this device. Id is the file's path. The file's name is the
    /// favorite key, so moving the presets folder keeps the favorites.</summary>
    public IReadOnlyList<PresetEntry> For(PresetTarget target) => library.List(settings.PresetsFolder())
        .Where(target.Fits)
        .Select(p => new PresetEntry(p.Path, p.DisplayName, "", PresetOrigin.User, KeyPrefix + "file:" + Path.GetFileName(p.Path)))
        .OrderBy(e => e.Name, System.StringComparer.CurrentCultureIgnoreCase)
        .ToArray();

    public bool IsFavorite(string key) => favorites.IsFavorite(key);
    public void ToggleFavorite(string key) => favorites.SetFavorite(key, !favorites.IsFavorite(key));
}

/// <summary>The device a saved preset has to be made for: a built-in kind, or a plug-in by its id.
/// <paramref name="DeviceName"/> is given for scripted devices, which share one kind.</summary>
public readonly record struct PresetTarget(PresetSurfaceKind Surface, int BuiltinKind, string PluginId = "", string DeviceName = "")
{
    public bool Fits(PresetInfo preset)
    {
        string kind = Surface switch
        {
            PresetSurfaceKind.Instrument => "instrument",
            PresetSurfaceKind.MidiEffect => "midi-effect",
            _ => "effect",
        };
        if (PluginId.Length > 0) return preset.Type == "plugin-" + kind && preset.PluginId == PluginId;
        return BuiltinKind >= 0 && preset.Type == "builtin-" + kind && preset.BuiltinKind == BuiltinKind
            && (DeviceName.Length == 0 || preset.DeviceName == DeviceName);
    }
}
