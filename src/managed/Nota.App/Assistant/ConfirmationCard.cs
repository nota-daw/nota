// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Assistant asks before a call that removes, overwrites, exports or switches versions
// (specs/124 FR-016, contracts/ui.md § Confirmation card): what the call will do in plain words,
// and Allow · Allow for this request · Deny. Return allows, Escape denies; there is no time
// limit — the request waits, and Stop cancels it. Return on a button presses that button. The card sits at the end of the chat while it
// waits and goes once answered (the step's line says how it went).

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Assistant;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class ConfirmationCard : Border
{
    private readonly Action<ConfirmationAnswer> _answer;
    private readonly Button _allow;
    private readonly HeldReturn _return;
    private bool _done;

    public ConfirmationCard(string what, Action<ConfirmationAnswer> answer, HeldReturn held)
    {
        (_answer, _return) = (answer, held);
        Background = NotaPalette.SurfaceCard;
        BorderBrush = NotaPalette.Warning;
        BorderThickness = new Thickness(1);
        CornerRadius = NotaRadius.Group;
        Padding = new Thickness(10, 8);
        Focusable = true;

        var title = new TextBlock
        {
            Text = Loc.T("assistant.tools.confirm_title"),
            FontFamily = NotaFonts.UiFamily,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = NotaPalette.TextPrimary,
        };
        var body = new SelectableTextBlock
        {
            Text = what,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = NotaFonts.UiFamily,
            FontSize = 12,
            Foreground = NotaPalette.TextSecondary,
            SelectionBrush = NotaPalette.AccentSoft,
        };
        _allow = Action(Loc.T("assistant.tools.allow"), ConfirmationAnswer.Allow, primary: true);
        var buttons = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 4, 0, 0),
            Children =
            {
                _allow,
                Action(Loc.T("assistant.tools.allow_request"), ConfirmationAnswer.AllowForRequest),
                Action(Loc.T("assistant.tools.deny"), ConfirmationAnswer.Deny),
            },
        };
        Child = new StackPanel { Spacing = 4, Children = { title, body, buttons } };
        Avalonia.Automation.AutomationProperties.SetName(this, Loc.T("assistant.tools.confirm_title") + " " + what);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    public void TakeFocus() => Dispatcher.UIThread.Post(() => _allow.Focus(), DispatcherPriority.Input);

    private Button Action(string label, ConfirmationAnswer a, bool primary = false)
    {
        var b = new Button { Content = label, Height = 26, Padding = new Thickness(10, 0), Margin = new Thickness(0, 0, 6, 4), Focusable = true, IsTabStop = true };
        if (primary) b.Classes.Add("primary");
        b.Click += (_, _) => Answer(a);
        return b;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _return.Repeats) e.Handled = true;   // held since before this card
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            if (e.Source is Button b && b != _allow) return;
            Answer(ConfirmationAnswer.Allow);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape) { Answer(ConfirmationAnswer.Deny); e.Handled = true; }
    }

    private void Answer(ConfirmationAnswer a)
    {
        if (_done) return;
        _done = true;
        IsEnabled = false;
        _answer(a);
    }
}
