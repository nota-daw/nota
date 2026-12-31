// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Nota.App;

/// <summary>A row of filter segments, each with a small count that its owner keeps current.</summary>
internal static class CountedSegments
{
    internal static Border Build(IReadOnlyList<string> labels, int picked, Action<int> pick, out TextBlock[] counts)
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new List<ToggleButton>();
        counts = new TextBlock[labels.Count];
        for (int i = 0; i < labels.Count; i++)
        {
            int idx = i;
            var count = counts[i] = new TextBlock { FontSize = 8.5, FontFamily = NotaFonts.ValuesFamily, VerticalAlignment = VerticalAlignment.Center };
            var b = new ToggleButton
            {
                Classes = { "seg" }, FontSize = 11, IsChecked = i == picked,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children = { new TextBlock { Text = labels[i], VerticalAlignment = VerticalAlignment.Center }, count },
                },
            };
            b.Click += (_, _) =>
            {
                for (int k = 0; k < segs.Count; k++) segs[k].IsChecked = k == idx;
                pick(idx);
            };
            segs.Add(b);
            strip.Children.Add(b);
        }
        return new Border { Classes = { "segmented" }, Child = strip };
    }
}
