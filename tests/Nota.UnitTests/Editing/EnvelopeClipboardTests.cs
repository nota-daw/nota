// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeClipboardTests
{
    private const double Gap = ControllerStroke.Junction;
    private static readonly EnvelopeBounds Clip = new(8, 0, 1), Pan = new(8, -1, 1);
    private static readonly AutomationPoint[] Points = [new(0, 0.9f, 0.6f), new(1, 0.2f, -0.5f), new(1.5f, 0.7f, 0.3f), new(2, 0.4f, 0.8f), new(6, 0.8f)];

    // Points 1 to 3 are selected.
    private static readonly EnvelopeItem[] Items = Points.Select((p, i) => new EnvelopeItem(p, i is > 0 and < 4)).ToArray();
    private static CopiedEnvelope Copied => CopiedEnvelope.Of(Items, null, Clip, "Volume")!;

    private static double At(IEnumerable<EnvelopeItem> items, double beat, double empty = 1) => AutomationRangeShift.ValueAt(items.Points(), beat, empty);

    private static void SameOutside(IReadOnlyList<EnvelopeItem> was, EnvelopeItem[] now, double start, double end)
    {
        for (double beat = 0; beat <= 8; beat += 0.01)
            if (beat < start - Gap || beat > end + Gap) Assert.Equal(At(was, beat), At(now, beat), 0.001);
    }

    private static AutomationPoint[] Selected(EnvelopeItem[] items) => items.Where(i => i.Selected).Select(i => i.Point).ToArray();

    [Fact]
    public void NothingSelectedCopiesNothing() => Assert.Null(CopiedEnvelope.Of([new(new(1, 1))], null, Clip, "Volume"));

    [Fact]
    public void PasteKeepsSpacingValuesAndBends()
    {
        var paste = Items.Paste(Copied, 3, between: false, 1, Clip);

        Assert.Equal([new(3, 0.2f, -0.5f), new(3.5, 0.7f, 0.3f), new(4, 0.4f)], Selected(paste.Items));
        Assert.Equal((3, 0, 0), (paste.Pasted, paste.Replaced, paste.LeftOut));
        Assert.Null(paste.Range);
        SameOutside(Items, paste.Items, 3, 4);
    }

    [Fact]
    public void PasteReplacesWhatItCovers()
    {
        var paste = Items.Paste(Copied, 0.75, between: false, 1, Clip);

        Assert.Equal(2, paste.Replaced);   // at 1 and 1.5; the one at 2 lies after it
        Assert.Equal(3, Selected(paste.Items).Length);
        SameOutside(Items, paste.Items, 0.75, 1.75);
    }

    [Fact]
    public void PasteBetweenPointsKeepsBoth()
    {
        var paste = Items.Paste(Copied, 1.25, between: true, 1, Clip);

        Assert.Equal(Points.Length + 3, paste.Items.Length);
        Assert.Equal(Points, paste.Items.Where(i => !i.Selected).Select(i => i.Point));
        Assert.Equal(0, paste.Replaced);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PastTheClipsEndTheLineStopsWhereItWouldBe(bool between)
    {
        var paste = Items.Paste(Copied, 7.25, between, 1, Clip);

        Assert.Equal((2, 1), (paste.Pasted, paste.LeftOut));
        Assert.Equal(8, paste.Items[^1].Point.Beat);
        Assert.Equal(At(Items, 1.75), At(paste.Items, 8), 0.001);
        Assert.Equal(At(Items, 1.6), At(paste.Items, 7.85), 0.001);
    }

    [Fact]
    public void AnotherKindKeepsTheHeight()
    {
        var pan = Items.Paste(Copied, 3, between: true, 0, Pan).Items;
        Assert.Equal([-0.6f, 0.4f, -0.2f], Selected(pan).Select(p => MathF.Round(p.Value, 4)));

        var back = CopiedEnvelope.Of(pan, null, Pan, "Pan")!;
        Assert.Equal([0.2f, 0.7f, 0.4f], Selected(Items.Paste(back, 3, true, 1, Clip).Items).Select(p => MathF.Round(p.Value, 4)));
    }

    [Fact]
    public void ARangeIsCopiedWithTheLineAtItsEdges()
    {
        var range = new EnvelopeRange(3, 5);   // no point in it
        var copy = CopiedEnvelope.Of(range.Cut(Items, 1, Clip), range, Clip, "Volume")!;
        var paste = Items.Paste(copy, 5, between: false, 1, Clip);

        Assert.True(copy.IsRange);
        Assert.Equal(new EnvelopeRange(5, 7), paste.Range);
        for (double beat = 0; beat <= 2; beat += 0.01) Assert.Equal(At(Items, 3 + beat), At(paste.Items, 5 + beat), 0.001);
        SameOutside(Items, paste.Items, 5, 7);
    }

    [Fact]
    public void ARangeRepeatsRightAfterItself()
    {
        var range = new EnvelopeRange(0.5, 2);
        IReadOnlyList<EnvelopeItem> items = Items;
        for (int i = 1; i <= 3; i++)
        {
            var copy = CopiedEnvelope.Of(range.Cut(items, 1, Clip), range, Clip, "Volume")!;
            var paste = items.Paste(copy, range.End, between: false, 1, Clip);
            (items, range) = (paste.Items, paste.Range!.Value);
        }

        Assert.Equal(new EnvelopeRange(5, 6.5), range);
        for (int i = 1; i <= 3; i++)
            for (double beat = 0.01; beat < 1.49; beat += 0.01) Assert.Equal(At(Items, 0.5 + beat), At(items, 0.5 + i * 1.5 + beat), 0.002);
        SameOutside(Items, [.. items], 2, 6.5);
    }

    [Fact]
    public void AnEmptyEnvelopeHoldsItsDefaultAroundThePaste()
    {
        var paste = Array.Empty<EnvelopeItem>().Paste(Copied, 3, between: false, 1, Clip);

        Assert.Equal(5, paste.Items.Length);
        SameOutside([], paste.Items, 3, 4);
    }

    [Fact]
    public void OnePointGoesInAsAClickWouldPutIt()
    {
        var copy = CopiedEnvelope.Of([new(new(1, 0.3f, 0.5f), true)], null, Clip, "Volume")!;
        var paste = Items.Paste(copy, 4, between: false, 1, Clip);

        Assert.Equal(Points.Length + 1, paste.Items.Length);
        Assert.Equal([new(4, 0.3f)], Selected(paste.Items));
    }
}
