// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;

namespace Nota.Presentation;

// The dialog edits a private copy until the musician accepts a named revision.
public sealed class TrackTemplateSaveModel(TrackTemplateCatalogue catalogue, int[] trackIds)
{
    private readonly List<TemplateFolder> _folders = catalogue.Folders.ToList();
    public void Add(TemplateFolder folder) => _folders.Add(folder);

    public IEnumerable<(Guid Id, string Path)> Choices(string rootLabel)
    {
        IEnumerable<(Guid, string)> Walk(Guid id, string path)
        {
            yield return (id, path);
            foreach (var child in _folders.Where(f => f.Parent == id).OrderBy(f => f.Name))
                foreach (var row in Walk(child.Id, path + " / " + child.Name)) yield return row;
        }
        return Walk(Guid.Empty, rootLabel);
    }

    public SaveTrackTemplate Request(Guid parent, string name, bool includeContent, bool copyMedia)
    {
        string normalized = TemplateNames.Normalize(name);
        var existing = catalogue.Entries.FirstOrDefault(e => e.Folder == parent && TemplateNames.Same(normalized, e.Name));
        return new(trackIds, parent, normalized, includeContent, copyMedia, existing?.Key);
    }
}
