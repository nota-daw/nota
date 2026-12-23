// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using CommunityToolkit.Mvvm.ComponentModel;
using Nota.Application;

namespace Nota.Presentation.Preferences;

/// <summary>The Detail panel placement, browser side and track-header side of Settings →
/// Layout (specs/138, specs/139), plus which block the page's preview highlights. A choice
/// that differs from the saved value writes once; external refresh never writes; reattach
/// re-reads. The View menu saves the header side too, so an open page follows it.</summary>
public sealed class LayoutViewModel(ISettingsService settings) : ObservableObject
{
    private bool _attached;
    private DetailPlacement _placement = DetailPlacements.Of(settings.Current);
    private BrowserSide _browserSide = BrowserSides.Of(settings.Current);
    private bool _headersRight = settings.Current.ArrangementHeadersRight;
    private LayoutBlock _highlight = LayoutBlock.Detail;

    public DetailPlacement Placement
    {
        get => _placement;
        private set => SetProperty(ref _placement, value);
    }

    /// <summary>Which side of the main window the browser sits on (specs/139, #624).</summary>
    public BrowserSide BrowserSide
    {
        get => _browserSide;
        private set => SetProperty(ref _browserSide, value);
    }

    public bool HeadersRight
    {
        get => _headersRight;
        private set => SetProperty(ref _headersRight, value);
    }

    /// <summary>The preview's highlighted block: the section under the pointer or focus,
    /// the Detail panel when there is none. Not saved.</summary>
    public LayoutBlock Highlight
    {
        get => _highlight;
        set => SetProperty(ref _highlight, value);
    }

    /// <summary>Starts following saved changes. A second call only re-reads.</summary>
    public void Attach()
    {
        Refresh();
        if (_attached) return;
        _attached = true;
        settings.Changed += Refresh;
    }

    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        settings.Changed -= Refresh;
    }

    public void ChoosePlacement(DetailPlacement placement)
    {
        if (settings.Current.DetailPanelPlacement != placement)
        {
            settings.Current.DetailPanelPlacement = placement;
            settings.Save();
        }
        Refresh();
    }

    public void ChooseBrowserSide(BrowserSide side)
    {
        if (settings.Current.BrowserSide != side)
        {
            settings.Current.BrowserSide = side;
            settings.Save();
        }
        Refresh();
    }

    public void ChooseHeadersRight(bool right)
    {
        if (settings.Current.ArrangementHeadersRight != right)
        {
            settings.Current.ArrangementHeadersRight = right;
            settings.Save();
        }
        Refresh();
    }

    private void Refresh()
    {
        Placement = DetailPlacements.Of(settings.Current);
        BrowserSide = BrowserSides.Of(settings.Current);
        HeadersRight = settings.Current.ArrangementHeadersRight;
    }
}
