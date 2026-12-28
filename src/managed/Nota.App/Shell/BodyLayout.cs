// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Nota.Application;

namespace Nota.App;

public partial class MainWindow
{
    // BodyGrid's columns are [browser][splitter][main *] and its rows the main view over the
    // docked Mixer and Detail panel (specs/054). This owns the parts the Detail placement
    // (specs/138) and the browser side (specs/139, #624) move: which column hosts the browser
    // and the main view, the browser column's width, and which cells the browser and the bottom
    // panels span. Bottom: the Mixer and Detail rows span all three columns, under the browser
    // too. Center: they sit in the main view's column and the browser runs down every row.
    // Browser right: the browser, its splitter and the main view swap columns 0 ↔ 2 and the
    // seam margins mirror — nothing is re-hosted, so every panel keeps its state. The browser
    // mirrors inside too (SetSide): the icon rail hugs the window's right edge. Filled with
    // the Detail panel, the body is one row across all columns either way.
    private sealed class BodyLayout(MainWindow window)
    {
        private const double BrowserDefaultWidth = 344;   // MainWindow.axaml's column width
        private const double BrowserMaxWidth = 480;       // MainWindow.axaml's column max

        private GridLength _browserWidth = new(BrowserDefaultWidth);   // restored on unfold / show
        private bool _browserFolded, _browserShownBeforeMaximize = true;
        private DetailPlacement _placement = DetailPlacement.Bottom;
        private BrowserSide _side = BrowserSide.Left;

        // The browser's column and the main view's, from the side in effect. Everything that
        // touches the body grid's columns goes through these — no hard-coded index outside.
        private int BrowserColumn => _side == BrowserSide.Right ? 2 : 0;
        private int MainColumn => _side == BrowserSide.Right ? 0 : 2;

        // The browser column's measured width — FitAssistant and anything else that needs the
        // room the browser takes reads this instead of assuming a column index.
        public double BrowserColumnWidth => window.BodyGrid.ColumnDefinitions[BrowserColumn].ActualWidth;

        public void Listen(ISettingsService settings)
        {
            // View ▸ Toggle browser hides it; its column gives the room to the main view.
            window.Browser.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) ApplyBrowserColumn(); };
            window.Browser.CollapsedChanged += Fold;
            if (window.Browser.IsCollapsed != _browserFolded) Fold(window.Browser.IsCollapsed);   // restored before we listened
            void Follow() => Place(DetailPlacements.Of(settings.Current), BrowserSides.Of(settings.Current));
            Follow();   // applies a saved side before the first paint — no flash
            window._bindings.Listen<Action>(Follow, h => settings.Changed += h, h => settings.Changed -= h);
        }

        private void Place(DetailPlacement placement, BrowserSide side)
        {
            bool sideChanged = side != _side;
            if (sideChanged)
            {
                Remember();   // read the dragged width back from the old browser column first
                _side = side;
                ApplySide();
                ApplyBrowserColumn(remember: false);
            }
            // A side change moves the main column too, so a Center body's bottom panels have to
            // follow it — rebuild the rows either way something moved.
            if (placement != _placement || sideChanged)
            {
                _placement = placement;
                window.LayoutBottomPanels();
            }
        }

        // The side swap: move the browser, the splitter and the main view between the columns
        // and mirror the seam margins, so the seam and the grab strip keep facing the main view.
        // The browser mirrors inside too (BrowserView.SetSide): its icon rail moves to the
        // window's edge on either side, with the divider and the active tick following.
        private void ApplySide()
        {
            bool right = _side == BrowserSide.Right;
            Grid.SetColumn(window.Browser, right ? 2 : 0);
            Grid.SetColumn(window.MainContent, right ? 0 : 2);
            Grid.SetColumn(window.BrowserSplitter, 1);
            window.Browser.Margin = new Thickness(right ? 1 : 0, 0, right ? 0 : 1, 0);
            window.BrowserSplitter.Margin = new Thickness(right ? -2 : -4, 0, right ? -4 : -2, 0);
            window.Browser.SetSide(_side);
        }

        // Called by LayoutBottomPanels once the rows are built.
        public void PlaceBottomPanels(int rowCount)
        {
            bool center = _placement == DetailPlacement.Center && !window._detailMaximized;
            int column = center ? MainColumn : 0, span = center ? 1 : 3;
            foreach (var c in new Control[] { window.MixerSplitter, window.MixerPanel, window.DetailSplitter, window.DetailEdge, window.DetailPanel, window.ControllerPanel, window.ControllerEdge })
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
            var width = window.BodyGrid.ColumnDefinitions[BrowserColumn].Width;
            if (!_browserFolded && width.IsAbsolute && width.Value > 0) _browserWidth = width;
        }

        // Authors both body columns for the side in effect. The browser's column: hidden or the
        // Detail panel filling the body → no width; folded → the rail's own width; otherwise the
        // width the user dragged it to (read back first, unless a reset has just chosen the
        // width). The main column always stretches.
        private void ApplyBrowserColumn(bool remember = true)
        {
            if (remember) Remember();
            var browser = window.BodyGrid.ColumnDefinitions[BrowserColumn];
            var main = window.BodyGrid.ColumnDefinitions[MainColumn];
            bool gone = window._detailMaximized || !window.Browser.IsVisible;
            main.MinWidth = 0;
            main.MaxWidth = double.PositiveInfinity;
            main.Width = new GridLength(1, GridUnitType.Star);
            browser.MinWidth = gone || _browserFolded ? 0 : 160;
            browser.MaxWidth = gone ? double.PositiveInfinity : BrowserMaxWidth;
            browser.Width = gone ? new GridLength(0) : _browserFolded ? GridLength.Auto : _browserWidth;
            window.BrowserSplitter.IsVisible = !gone && !_browserFolded;
        }
    }
}