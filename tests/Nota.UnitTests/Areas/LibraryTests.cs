// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Samples;
using Nota.Presentation;
using Nota.Tests.Browser;
using Xunit;

namespace Nota.UnitTests.Areas;

public class LibraryTests
{
    [Fact]
    public async Task L1_ReindexKeepsExpansionAndActiveSampleFilter()
    {
        using var fixture = new BrowserFixture();
        var model = fixture.Model;
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fixture.FilePath)!, "Kit")).FullName;
        string kick = Path.Combine(folder, "kick.wav");
        File.WriteAllBytes(kick, []);
        await model.RebuildSamplesAsync();
        Assert.NotNull(model.RevealSample(kick));
        var filter = new SampleFilter(BpmMin: 120);
        model.SampleFilter = filter;
        await model.RebuildSamplesAsync();
        Assert.Equal(filter, model.SampleFilter);
        Assert.DoesNotContain(model.Samples, row => row.Path == kick);
        model.SampleFilter = SampleFilter.Empty;
        Assert.Contains(model.Samples, row => row.Path == kick);
    }

    [Fact]
    public void L2_PresetSearchDoesNotPersistExpansion()
    {
        var patch = new BrowserItem { Name = "Warm", Kind = BrowserItemKind.Preset };
        var folder = new BrowserItem { Name = "Bass", Kind = BrowserItemKind.Folder, Children = { patch } };
        Assert.Equal([folder, patch], LibraryRows.Presets([folder], "warm"));
        Assert.Equal([folder, patch], LibraryRows.Presets([folder], " Bass "));
        Assert.False(folder.IsExpanded);
        Assert.Same(folder, Assert.Single(LibraryRows.Presets([folder], "")));
    }
}
