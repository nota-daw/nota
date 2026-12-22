// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia.Controls;
using Nota.Presentation.Devices;

namespace Nota.App;

// A page and its right-hand controls are built lazily, once per open effect.
// Readout callbacks and telemetry belong to the body that created the pages.
internal static class EffectTabPages
{
    internal sealed record Page(string Label, Func<Control> Centre, Func<(Control Head, Control Body)> Panel);

    internal static Control Build(ContentControl head, ContentControl panel, Control extras,
        Action<int> select, Action sync, Action refresh, params Page[] pages)
    {
        var tabs = new DeviceTabs(Array.ConvertAll(pages, page => page.Label));
        var centres = new Control?[pages.Length];
        var panels = new (Control Head, Control Body)?[pages.Length];
        Control Centre(int i) => centres[i] ??= pages[i].Centre();
        void ShowPanel(int i)
        {
            var controls = panels[i] ??= pages[i].Panel();
            head.Content = controls.Head;
            panel.Content = controls.Body;
            sync();
        }
        var frame = DeviceTabFrame.Build(tabs, new ContentControl(), Centre, i =>
        {
            select(i);
            ShowPanel(i);
            refresh();
        }, extras);
        ShowPanel(tabs.Selected);
        return frame;
    }
}
