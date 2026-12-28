// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Detail;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>H1–H2 (#1247, 011): what moves when the Devices/Clip editors change host. The
/// instance identity, the clip target and the released listeners are checked headlessly in
/// <c>--detail-selection</c>.</summary>
public class EditorHostTests
{
    [Theory]
    [InlineData(true, true, DetachedClipContent.Current)]
    [InlineData(true, false, DetachedClipContent.Current)]
    [InlineData(false, true, DetachedClipContent.Last)]
    [InlineData(false, false, DetachedClipContent.Placeholder)]
    public void H1_UndockTakesTheEditorOnScreenThenTheLastOne(bool shown, bool kept, DetachedClipContent expected)
        => Assert.Equal(expected, EditorHostTransfer.Undock(shown, kept));

    [Theory]
    [InlineData(7, 3, 7)]
    [InlineData(7, 0, 7)]
    [InlineData(0, 3, 3)]
    [InlineData(-1, 3, 3)]
    [InlineData(-1, -1, 0)]
    [InlineData(0, 0, 0)]
    public void H2_DockReopensDevicesForTheSelectedTrackThenTheLastInstrument(int selected, int last, int expected)
        => Assert.Equal(expected, EditorHostTransfer.DockDevicesTrack(selected, last));
}
