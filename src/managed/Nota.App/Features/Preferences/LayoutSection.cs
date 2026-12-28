// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.ComponentModel;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation.Preferences;

namespace Nota.App.Features.Preferences;

/// <summary>Settings → Layout (specs/138, specs/139): the window preview, then the browser
/// side, the Detail panel placement, the track-header side (moved from Appearance) and the
/// clip editor panel side (moved from Editing), each as a row of cards. The view model follows
/// saved changes while the page is on screen, so the View menu's header toggle repaints it;
/// the clip panel side lives in <see cref="ClipPanelPrefs"/>, which open editors and the main
/// window follow.</summary>
internal static class LayoutSection
{
    internal static Control Build(LayoutViewModel model,
        Func<Control[], Control> sections, Func<string, double, Control[], Control> section,
        Func<string, Control> caption)
    {
        var preview = new LayoutPreview();

        var placement = ChoiceCards.Build(new (DetailPlacement, string, string?)[]
            {
                (DetailPlacement.Bottom, Loc.T("preferences.layout.bottom"), Loc.T("preferences.layout.bottom_caption")),
                (DetailPlacement.Center, Loc.T("preferences.layout.center"), Loc.T("preferences.layout.center_caption")),
            }, () => model.Placement, model.ChoosePlacement);
        var browserSide = ChoiceCards.Build(new (BrowserSide, string, string?)[]
            {
                (BrowserSide.Left, Loc.T("preferences.left"), null),
                (BrowserSide.Right, Loc.T("preferences.right"), null),
            }, () => model.BrowserSide, model.ChooseBrowserSide);
        var headers = ChoiceCards.Build(new (bool, string, string?)[]
            {
                (false, Loc.T("preferences.left"), null),
                (true, Loc.T("preferences.right"), null),
            }, () => model.HeadersRight, model.ChooseHeadersRight);
        var clipPanel = ChoiceCards.Build(new (ClipPanelSide, string, string?)[]
            {
                (ClipPanelSide.Left, Loc.T("preferences.left"), null),
                (ClipPanelSide.Right, Loc.T("preferences.right"), null),
            }, () => ClipPanelPrefs.Side, ClipPanelPrefs.SetSide);

        var browserSection = section(Loc.T("preferences.layout.browser"), 10,
            new[] { caption(Loc.T("preferences.layout.browser_caption")), browserSide.Control });
        var detailSection = section(Loc.T("preferences.layout.detail_panel"), 10,
            new[] { caption(Loc.T("preferences.layout.detail_panel_caption")), placement.Control });
        var headerSection = section(Loc.T("preferences.track_headers"), 10,
            new[] { caption(Loc.T("preferences.layout.track_headers_caption")), headers.Control });
        var clipSection = section(Loc.T("preferences.layout.clip_panel"), 10,
            new[] { caption(Loc.T("preferences.clip_panel_hint")), clipPanel.Control });
        ChoiceCards.Highlights(browserSection, model, LayoutBlock.Browser);
        ChoiceCards.Highlights(detailSection, model, LayoutBlock.Detail);
        ChoiceCards.Highlights(headerSection, model, LayoutBlock.Headers);
        ChoiceCards.Highlights(clipSection, model, LayoutBlock.Detail);

        var host = sections(new[]
        {
            section(Loc.T("preferences.layout.preview"), 10, new Control[] { preview }),
            browserSection, detailSection, headerSection, clipSection,
        });

        void Show()
        {
            placement.Show();
            browserSide.Show();
            headers.Show();
            clipPanel.Show();
            preview.Show(model.Placement, model.BrowserSide, model.HeadersRight, model.Highlight);
        }
        void OnModel(object? _, PropertyChangedEventArgs e) => Show();
        void OnClipSide() => clipPanel.Show();
        host.AttachedToVisualTree += (_, _) =>
        {
            model.PropertyChanged -= OnModel;
            model.PropertyChanged += OnModel;
            ClipPanelPrefs.SideChanged -= OnClipSide;
            ClipPanelPrefs.SideChanged += OnClipSide;
            model.Attach();
            Show();
        };
        host.DetachedFromVisualTree += (_, _) =>
        {
            model.Detach();
            model.PropertyChanged -= OnModel;
            ClipPanelPrefs.SideChanged -= OnClipSide;
        };
        Show();
        return host;
    }
}
