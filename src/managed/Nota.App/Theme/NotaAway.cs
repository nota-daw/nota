// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Brushes follow the theme wherever they are, but corners, typefaces and text sizes are laid over each
// control when they change, window by window. A page that is in no window then, such as another tab of a
// device card or a closed menu, is reached here: it takes them on when it comes back.

using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.VisualTree;

namespace Nota.App;

internal static class NotaAway
{
    // How many times the open windows have been changed, and for the top of a page, how many of them it has seen.
    private static int _changes;
    private static readonly AttachedProperty<int> SeenProperty = AvaloniaProperty.RegisterAttached<Visual, int>("NotaSeenChanges", typeof(NotaAway));
    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        Visual.VisualParentProperty.Changed.AddClassHandler<Visual>((page, e) => Moved(page, e.OldValue as Visual, e.NewValue as Visual));
    }

    /// <summary>The open windows were given other corners, typefaces or text sizes. Before the first window there is
    /// nothing that could have been left behind.</summary>
    public static void Changed()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { Windows.Count: > 0 }) _changes++;
    }

    private static void Moved(Visual page, Visual? from, Visual? to)
    {
        if (_changes == 0) return;
        if (to is null)
        {
            if (from?.IsAttachedToVisualTree() == true) page.SetValue(SeenProperty, _changes);
            return;
        }
        if (page.GetValue(SeenProperty) == _changes) return;
        if (!to.IsAttachedToVisualTree())
        {
            // The page it was put on is away itself, and no longer all up to date.
            (to.GetVisualAncestors().LastOrDefault() ?? to).ClearValue(SeenProperty);
            return;
        }
        NotaSkin.Reapply(page);
        NotaTextSize.Reapply(page);
        page.SetValue(SeenProperty, _changes);
    }
}
