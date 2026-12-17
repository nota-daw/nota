// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Engine;
using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests;

public class TemplatePolicyTests
{
    private static readonly TemplateTrack[] Rows =
    [
        new(1, "Group", TrackKind.Group, -1), new(2, "Child", TrackKind.Group, 1),
        new(3, "Room", TrackKind.Audio, 2), new(4, "Guide", TrackKind.Audio, -1)
    ];

    [Fact]
    public void RoutesRequireOneExactNameAndKind()
    {
        var room = new TemplateTrack(5, "Room", TrackKind.Return, -1);
        Assert.Null(TemplateRouting.Match(Rows, "Room", TrackKind.Return).Id);
        Assert.Equal(5, TemplateRouting.Match([.. Rows, room], "Room", TrackKind.Return).Id);
        var ambiguous = TemplateRouting.Match([room, room with { Id = 6 }], "Room", TrackKind.Return);
        Assert.True(ambiguous.Ambiguous);
        Assert.Null(ambiguous.Id);
        Assert.Null(TemplateRouting.Match([room], "room", TrackKind.Return).Id);
    }

    [Fact]
    public void GroupInsertionFollowsDescendantsAndRejectsStaleAnchors()
    {
        Assert.Equal((1, 3), TemplateRouting.Position(Rows, new TemplatePlacement.Header(1))!.Value);
        Assert.Equal((2, 3), TemplateRouting.Position(Rows, new TemplatePlacement.Header(3))!.Value);
        Assert.Equal((-1, -1), TemplateRouting.Position(Rows, new TemplatePlacement.Append())!.Value);
        Assert.Null(TemplateRouting.Position(Rows, new TemplatePlacement.Header(77)));
        Assert.Null(TemplateRouting.Position(Rows, new TemplatePlacement.Gap(3, 0)));
        Assert.Null(TemplateRouting.Position(Rows, new TemplatePlacement.Gap(null, 5)));
    }

    [Fact]
    public void DialogBindsTheSelectedFolderAndRevision()
    {
        var parent = new TemplateFolder(Guid.NewGuid(), Guid.Empty, "Guitars");
        var child = new TemplateFolder(Guid.NewGuid(), parent.Id, "Electric");
        var revision = new TemplateRevision(Guid.NewGuid(), Guid.NewGuid());
        var tree = new TrackTemplateCatalogue([parent, child], [new(revision, child.Id, "Rhythm")]);
        var model = new TrackTemplateSaveModel(tree, [8, 12]);
        Assert.Equal("Root / Guitars / Electric", model.Choices("Root").Last().Path);
        Assert.Null(model.Request(parent.Id, "Rhythm", false, true).Replace);
        var request = model.Request(child.Id, " rhythm ", true, false);
        Assert.Equal(revision, request.Replace);
        Assert.Equal(new[] { 8, 12 }, request.TrackIds);
        Assert.True(request.IncludeContent);
        Assert.False(request.CopyMedia);
        Assert.Throws<ArgumentException>(() => model.Request(parent.Id, " ", false, true));
    }
}
