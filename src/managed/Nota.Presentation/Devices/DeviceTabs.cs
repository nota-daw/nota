// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Devices;

/// <summary>The page one device card shows: its tab names and the selected one. Each card owns
/// its own instance. A pick raises <see cref="Changed"/> once with the new page, after
/// <see cref="Selected"/> holds it; a pick of the open page raises it again, so the card shows
/// and refreshes that page as a click always did. Selecting a page edits nothing.</summary>
public sealed class DeviceTabs
{
    public DeviceTabs(IReadOnlyList<string> tabs, int initial = 0)
    {
        if (tabs.Count == 0) throw new ArgumentException("A tab frame needs at least one tab.", nameof(tabs));
        ArgumentOutOfRangeException.ThrowIfNegative(initial);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(initial, tabs.Count);
        Tabs = tabs;
        Selected = initial;
    }

    public IReadOnlyList<string> Tabs { get; }

    public int Selected { get; private set; }

    public event Action<int>? Changed;

    public void Select(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Tabs.Count);
        Selected = index;
        Changed?.Invoke(index);
    }
}
