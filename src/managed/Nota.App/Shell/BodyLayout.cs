// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia.Controls;
using Nota.Application;

namespace Nota.App;

public partial class MainWindow
{
    // BodyGrid's columns are [browser][splitter][main *] and its rows the main view over the
    // docked Mixer and Detail panel (specs/054). This owns the parts the Detail placement
    // (specs/138, Preferences › Layout) moves: the browser column's width and which cells the
    // browser and the bottom panels span. Bottom: the Mixer and Detail rows span all three
    // columns, under the browser too. Center: they sit in the main view's column and the browser
    // runs down every row. Only spans change — nothing is re-hosted, so every panel keeps its
    // state. Filled with the Detail panel, the body is one row across all columns either way.
    private sealed class BodyLayout(MainWindow window)
    {
        private const double BrowserDefaultWidth = 344;   // MainWindow.axaml's column width

        private GridLength _browserWidth = new(BrowserDefaultWidth);   // restored on unfold / show
        private bool _browserFolded, _browserShownBeforeMaximize = true;
        private DetailPlacement _placement = DetailPlacement.Bottom;

        public void Listen(ISettingsService settings)
        {
            // View ▸ Toggle browser hides it; its column gives the room to the main view.
            window.Browser.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) ApplyBrowserColumn(); };
            window.Browser.CollapsedChanged += Fold;
            if (window.Browser.IsCollapsed != _browserFolded) Fold(window.Browser.IsCollapsed);   // restored before we listened
            void Follow() => Place(DetailPlacements.Of(settings.Current));
            Follow();
            window._bindings.Listen<Action>(Follow, h => settings.Changed += h, h => settings.Changed -= h);
        }

        private void Place(DetailPlacement placement)
        {
            if (placement == _placement) return;
            _placement = placement;
            window.LayoutBottomPanels();
        }

        // Called by LayoutBottomPanels once the rows are built.
        public void PlaceBottomPanels(int rowCount)
        {
            bool center = _placement == DetailPlacement.Center && !window._detailMaximized;
            int column = center ? 2 : 0, span = center ? 1 : 3;
            foreach (var c in new Control[] { window.MixerSplitter, window.MixerPanel, window.DetailSplitter, window.DetailEdge, window.DetailPanel })
            {
                Grid.SetColumn(c, column);
                Grid.SetColumnSpan(c, span);
            }
            Grid.SetRowSpan(window.Browser, center ? rowCount : 1);
            Grid.SetRowSpan(window.BrowserSplitter, center ? rowCount : 1);
        }

        // The editor filling the body hides the browser and the main view; the browser comes
        // back only if it was shown — one hidden with View ▸ Toggle browser stays hidden.
        public void Maximize(bool on)
        {
            if (on) { _browserShownBeforeMaximize = window.Browser.IsVisible; window.Browser.IsVisible = false; }
            else if (_browserShownBeforeMaximize) window.Browser.IsVisible = true;
            window.MainContent.IsVisible = !on;
            ApplyBrowserColumn();
        }

        // Double-clicking the splitter puts the column back at its default width.
        public void ResetBrowserWidth()
        {
            _browserWidth = new GridLength(BrowserDefaultWidth);
            ApplyBrowserColumn(remember: false);
        }

        // Folded, the column hugs the rail and the splitter goes away — there's nothing to resize.
        private void Fold(bool folded)
        {
            Remember();
            _browserFolded = folded;
            ApplyBrowserColumn();
        }

        // A splitter drag writes the column directly: read it back before the width goes.
        private void Remember()
        {
            var width = window.BodyGrid.ColumnDefinitions[0].Width;
            if (!_browserFolded && width.IsAbsolute && width.Value > 0) _browserWidth = width;
        }

        // Hidden or the Detail panel filling the body → no width; folded → the rail's own
        // width; otherwise the width the user dragged it to (read back first, unless a reset
        // has just chosen the width).
        private void ApplyBrowserColumn(bool remember = true)
        {
            if (remember) Remember();
            var column = window.BodyGrid.ColumnDefinitions[0];
            bool gone = window._detailMaximized || !window.Browser.IsVisible;
            column.MinWidth = gone || _browserFolded ? 0 : 160;
            column.Width = gone ? new GridLength(0) : _browserFolded ? GridLength.Auto : _browserWidth;
            window.BrowserSplitter.IsVisible = !gone && !_browserFolded;
        }
    }
}
