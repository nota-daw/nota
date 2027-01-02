// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Xunit;

namespace Nota.UnitTests;

public class TemplateLibraryTests
{
    [Theory]
    [InlineData(" ")]
    [InlineData("..")]
    [InlineData("../vocals")]
    [InlineData("a\\b")]
    public void InvalidNamesCannotEscapeFolder(string name) =>
        Assert.Throws<ArgumentException>(() => TemplateNames.Normalize(name));

    [Fact]
    public void MatchingTrimsAndIgnoresCase()
    {
        Assert.True(TemplateNames.Same("Rhythm", " rhythm "));
        Assert.Equal("Rhythm", TemplateNames.Normalize(" Rhythm "));
        var request = new SaveTrackTemplate([1], Guid.Empty, "Rhythm");
        Assert.False(request.IncludeContent);
        Assert.True(request.CopyMedia);
    }
}
