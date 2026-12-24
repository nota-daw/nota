// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;

namespace Nota.Presentation.Devices;

public static class MidiCardSize
{
    public static int FindView(int count, Func<int, string> name)
    {
        for (int i = count - 1; i >= 0; i--)
            if (DeviceView.IsViewParam(name(i))) return i;
        return -1;
    }

    public static int Segment(CardSize size) => size switch { CardSize.S => 0, CardSize.XL => 2, _ => 1 };
    public static CardSize Size(int segment) => segment switch { 0 => CardSize.S, 2 => CardSize.XL, _ => CardSize.L };
}
