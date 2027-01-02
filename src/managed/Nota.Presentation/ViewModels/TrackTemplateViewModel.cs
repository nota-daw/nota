// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Localization;

namespace Nota.Presentation;

public sealed partial class BrowserViewModel
{
    private readonly List<BrowserItem> _templateRoots = [];
    public BrowserItem SetTemplates(TrackTemplateCatalogue catalogue, string libraryDirectory)
    {
        var root = PresetTree.Templates(catalogue, _expandedTreeKeys, libraryDirectory);
        _templateRoots.Clear();
        _templateRoots.Add(root);
        RebuildPresetVisible();
        return root;
    }
}

internal static class PresetTree
{
    internal static string CategoryOf(string type)
        => type.Contains("midi", StringComparison.OrdinalIgnoreCase) ? "MIDI Effects"
         : type.Contains("instrument", StringComparison.OrdinalIgnoreCase) ? "Instruments"
         : "Audio Effects";

    // The shown name of a category id from CategoryOf.
    internal static string CategoryName(string category) => category switch
    {
        "MIDI Effects" => Loc.T("browser.midi_effects"),
        "Instruments" => Loc.T("common.instruments"),
        _ => Loc.T("browser.audio_effects"),
    };



    internal static BrowserItem Templates(TrackTemplateCatalogue catalogue, HashSet<string> expanded, string libraryDirectory)
    {
        BrowserItem Folder(Guid id, string name, int depth)
        {
            string path = $"track-template:{id:N}";
            var row = new BrowserItem { Name = name, Kind = BrowserItemKind.Folder, Depth = depth,
                TemplateLibraryDirectory = id == Guid.Empty ? libraryDirectory : null,
                TemplateFolder = id == Guid.Empty ? null : (id, catalogue),
                Path = path, IsExpanded = expanded.Contains(path) };
            foreach (var folder in catalogue.Folders.Where(f => f.Parent == id).OrderBy(f => f.Name))
                row.Children.Add(Folder(folder.Id, folder.Name, depth + 1));
            foreach (var item in catalogue.Entries.Where(e => e.Folder == id).OrderBy(e => e.Name))
                row.Children.Add(new BrowserItem { Name = item.Name, Kind = BrowserItemKind.TrackTemplate,
                    Depth = depth + 1, Template = item.Key });
            return row;
        }
        return Folder(Guid.Empty, Loc.T("browser.track_templates"), 0);
    }
    // Fetches or creates a preset-tree folder node (category or device), keyed for expansion
    // persistence and linked under `parent`.
    internal static BrowserItem GetOrAddPresetFolder(HashSet<string> expanded, Dictionary<string, BrowserItem> index, string key,
                                             string name, string expandKey, int depth, List<BrowserItem> parent)
    {
        if (index.TryGetValue(key, out var node)) return node;
        node = new BrowserItem
        {
            Name = name,
            Kind = BrowserItemKind.Folder,
            Sub = "",
            Path = expandKey,
            Depth = depth,
            IsExpanded = expanded.Contains(expandKey),
        };
        index[key] = node;
        parent.Add(node);
        return node;
    }

}
