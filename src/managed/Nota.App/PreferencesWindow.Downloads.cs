// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Preferences → Downloads: one page for Plug-ins, Sample Packs, AI Models, Themes and Skills, picked with a
// switch beside the title (PreferencesWindow.Store.cs / .Samples.cs / .Models.cs build each).
// The title, switch and intro scroll away; the filter / search / Refresh toolbar sticks to the
// top of the pane. It lives in an overlay above the ScrollViewer, held level with a spacer in
// the scrolled content until the spacer passes the top edge, and gets a hairline underneath
// once rows slide below it.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private static readonly string[] DownloadSources = { Loc.T("preferences.plug_ins"), Loc.T("preferences.downloads.sample_packs"), Loc.T("preferences.downloads.ai_models"), Loc.T("preferences.downloads.themes"), Loc.T("preferences.downloads.skills") };
    private int _downloadSource;   // 0 = plug-ins, 1 = sample packs, 2 = AI models, 3 = themes, 4 = skills; kept for the window's life

    private readonly SkillsPage _skillsPage = new();
    private readonly IModelStore _models = App.Services.GetRequiredService<IModelStore>();
    private ModelsPage? _modelsPage;
    private ModelsPage ModelsList => _modelsPage ??= new(this, _models, Generation);

    /// <summary>What Generate audio works with, for its models among the AI Models (specs/152).</summary>
    public GenerateServices? Generation { get; init; }

    private Control DownloadsPane(Control header)
    {
        (Control? toolbar, Control body) = _downloadSource switch { 0 => StoreParts(), 1 => PackParts(), 2 => ModelsList.Build(), 4 => _skillsPage.Build(), _ => (null, ThemesCatalogPane()) };
        var intro = Caption(_downloadSource switch { 0 => StoreIntro, 1 => PacksIntro, 2 => ModelsPage.ModelsIntro, 4 => Loc.T("preferences.skills.intro"), _ => Loc.T("preferences.theme_registry.intro") }, muted: true);
        intro.MaxWidth = 600;
        intro.HorizontalAlignment = HorizontalAlignment.Left;
        intro.Margin = new Thickness(0, 0, 0, 4);

        // Title row: the page header left, the registry switch right.
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new ToggleButton[DownloadSources.Length];
        for (int i = 0; i < DownloadSources.Length; i++)
        {
            int idx = i;
            segs[i] = new ToggleButton { Classes = { "seg" }, FontSize = 11, IsChecked = i == _downloadSource, Content = DownloadSources[i] };
            segs[i].Click += (_, _) =>
            {
                segs[idx].IsChecked = idx == _downloadSource;   // a toggle never clears itself
                if (idx == _downloadSource) return;
                _downloadSource = idx;
                Select("Downloads");
            };
            strip.Children.Add(segs[i]);
        }
        header.Margin = new Thickness(0);
        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 16) };
        titleRow.Children.Add(header);
        var sw = new Border { Classes = { "segmented" }, Child = strip, VerticalAlignment = VerticalAlignment.Bottom };
        Grid.SetColumn(sw, 1);
        titleRow.Children.Add(sw);

        // The toolbar sits in the overlay; the spacer keeps its place in the flow.
        var spacer = new Border();
        var pinned = new Border
        {
            Background = Ground, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(32, 10, 32 - ScrollBarWidth, 10), Margin = new Thickness(0, 0, ScrollBarWidth, 0),
            VerticalAlignment = VerticalAlignment.Top, Child = toolbar,
            RenderTransform = new TranslateTransform(),
        };
        if (toolbar is null) intro.Margin = new Thickness(0, 0, 0, 18);   // no toolbar: the list follows the intro
        var content = new StackPanel { Children = { titleRow, intro, spacer, body } };
        var scroll = new ScrollViewer
        {
            Content = new Border { Padding = new Thickness(32, 26, 32, 40), Child = content },
        };

        void Place()
        {
            spacer.Height = pinned.Bounds.Height;
            // The spacer's top in the viewport: its place in the content (under the 26 px top
            // padding) less how far the content has scrolled.
            double top = spacer.Bounds.Y + 26 - scroll.Offset.Y;
            ((TranslateTransform)pinned.RenderTransform!).Y = Math.Max(0, top);
            pinned.BorderBrush = top < 0 ? Hairline : Brushes.Transparent;
        }
        if (toolbar is null) return scroll;
        scroll.ScrollChanged += (_, _) => Place();
        pinned.SizeChanged += (_, _) => Place();
        content.LayoutUpdated += (_, _) => Place();

        return new Panel { Children = { scroll, pinned } };
    }

    // ScrollBar:vertical width in NotaTheme.axaml: the overlay stops short of it.
    private const double ScrollBarWidth = 9;
}
