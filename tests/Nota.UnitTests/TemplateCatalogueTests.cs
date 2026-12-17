// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Presentation;
using Nota.Tests.Browser;
using Xunit;

namespace Nota.UnitTests;

public class TemplateCatalogueTests
{
    [Fact]
    public void BrowserAndSaveDialogKeepDistinctPathsAcrossRefresh()
    {
        using var fixture = new BrowserFixture();
        var browser = fixture.Model;
        var empty = browser.SetTemplates(new([], []), "library");
        Assert.False(empty.HasChildren);
        Assert.Equal("library", empty.TemplateLibraryDirectory);

        var guitars = new TemplateFolder(Guid.NewGuid(), Guid.Empty, "Guitars");
        var electric = new TemplateFolder(Guid.NewGuid(), guitars.Id, "Electric");
        var acoustic = new TemplateFolder(Guid.NewGuid(), guitars.Id, "Acoustic");
        var left = new TrackTemplateEntry(new(Guid.NewGuid(), Guid.NewGuid()), acoustic.Id, "Rhythm");
        var right = new TrackTemplateEntry(new(Guid.NewGuid(), Guid.NewGuid()), electric.Id, "Rhythm");
        var tree = new TrackTemplateCatalogue([electric, guitars, acoustic], [right, left]);
        var root = browser.SetTemplates(tree, "library");
        browser.ToggleExpand(root);
        var parent = Assert.Single(root.Children);
        browser.ToggleExpand(parent);
        foreach (var child in parent.Children) browser.ToggleExpand(child);
        var save = new TrackTemplateSaveModel(tree, [42]);
        Assert.Equal(save.Choices(root.Name).Skip(2).Select(row => row.Id),
            parent.Children.Select(child => child.TemplateFolder!.Value.Id));
        Assert.Equal(right.Key, save.Request(electric.Id, "Rhythm", false, true).Replace);

        var replacement = right with { Key = right.Key with { Revision = Guid.NewGuid() } };
        browser.SetTemplates(tree with { Entries = [replacement, left] }, "library");
        Assert.Equal(new[] { left.Key, replacement.Key },
            browser.Presets.Where(row => row.Template.HasValue).Select(row => row.Template!.Value));
    }
}
