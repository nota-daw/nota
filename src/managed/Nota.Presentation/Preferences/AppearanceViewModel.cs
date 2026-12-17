// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using CommunityToolkit.Mvvm.ComponentModel;
using Nota.Application;

namespace Nota.Presentation.Preferences;

/// <summary>The track-header side and menu-bar choices of Settings → Appearance. A choice
/// that differs from the saved value writes once. External refresh never writes. Reattach
/// re-reads current state. The View menu saves the same settings, so an open pane follows it.</summary>
public sealed class AppearanceViewModel(ISettingsService settings) : ObservableObject
{
    private bool _attached;
    private bool _detailTabText = settings.Current.DetailTabText;
    public bool DetailTabText
    {
        get => _detailTabText;
        private set => SetProperty(ref _detailTabText, value);
    }

    public void ChooseDetailTabText(bool text)
    {
        if (settings.Current.DetailTabText != text)
        {
            settings.Current.DetailTabText = text;
            settings.Save();
        }
        Refresh();
    }

    private bool _headersRight = settings.Current.ArrangementHeadersRight;
    private bool _menuBarShown = settings.Current.ShowMenuBar;

    public bool HeadersRight
    {
        get => _headersRight;
        private set => SetProperty(ref _headersRight, value);
    }

    public bool MenuBarShown
    {
        get => _menuBarShown;
        private set => SetProperty(ref _menuBarShown, value);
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

    public void ChooseHeadersRight(bool right)
    {
        if (settings.Current.ArrangementHeadersRight != right)
        {
            settings.Current.ArrangementHeadersRight = right;
            settings.Save();
        }
        Refresh();
    }

    public void ChooseMenuBar(bool shown)
    {
        if (settings.Current.ShowMenuBar != shown)
        {
            settings.Current.ShowMenuBar = shown;
            settings.Save();
        }
        Refresh();
    }

    private void Refresh()
    {
        DetailTabText = settings.Current.DetailTabText;
        HeadersRight = settings.Current.ArrangementHeadersRight;
        MenuBarShown = settings.Current.ShowMenuBar;
    }
}
