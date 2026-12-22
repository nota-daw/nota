// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The musician's say over downloads an agent asks for (specs/143 FR-016, clarification Q3): one
// modal prompt per request, listing every item with a checkbox — name, what it is, size,
// licence and where it comes from — and Approve / Deny. Approve returns the ticked items; Deny,
// closing the window or the request being cancelled return none. QueuedInstallApproval, around
// it in the composition root, makes a second request wait until the open prompt is answered.
// With no main window (a headless run) every request is denied.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

public sealed class InstallApprovalPrompt : IInstallApproval
{
    public Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct) =>
        items.Count == 0 || ct.IsCancellationRequested
            ? Task.FromResult<IReadOnlyList<InstallItem>>([])
            : Dispatcher.UIThread.InvokeAsync(() => ShowAsync(items, ct));

    private static async Task<IReadOnlyList<InstallItem>> ShowAsync(IReadOnlyList<InstallItem> items, CancellationToken ct)
    {
        if ((Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is not { IsVisible: true } owner)
            return [];
        var window = new InstallApprovalWindow(items);
        // The agent withdrew the request (its call was cancelled or the client went away).
        using var withdraw = ct.Register(() => Dispatcher.UIThread.Post(() => window.Close(null)));
        var approved = await window.ShowDialog<IReadOnlyList<InstallItem>?>(owner);
        return ct.IsCancellationRequested ? [] : approved ?? [];
    }
}

internal sealed class InstallApprovalWindow : NotaWindow
{
    public InstallApprovalWindow(IReadOnlyList<InstallItem> items)
    {
        bool removing = items.All(i => i.Action == "remove");
        Title = removing ? Loc.T("install_approval.title_remove") : Loc.T("install_approval.title");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.Panel;

        var approve = new Button { Content = removing ? Loc.T("install_approval.remove") : Loc.T("install_approval.approve"), Classes = { "primary" } };
        var deny = new Button { Content = Loc.T("install_approval.deny"), Classes = { "ghost" } };
        var boxes = new List<(CheckBox Box, InstallItem Item)>();
        var list = new StackPanel { Spacing = 10 };
        foreach (var item in items)
        {
            var box = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Top };
            box.IsCheckedChanged += (_, _) => approve.IsEnabled = boxes.Any(b => b.Box.IsChecked == true);
            AutomationName(box, item.Name);
            box.Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = $"{item.Name}  ·  {ActionLabel(item.Action)}", TextWrapping = TextWrapping.Wrap },
                    new TextBlock
                    {
                        Text = string.Join("  ·  ", new[] { StoreLabel(item.Store), KindLabel(item), item.Size > 0 ? NotaNum.Bytes(item.Size) : null,
                            string.IsNullOrEmpty(item.License) ? null : item.License, SourceLabel(item) }.Where(s => !string.IsNullOrEmpty(s))),
                        FontSize = 11, Foreground = NotaPalette.TextSecondary, TextWrapping = TextWrapping.Wrap,
                    },
                },
            };
            boxes.Add((box, item));
            list.Children.Add(box);
        }
        approve.Click += (_, _) => Close((IReadOnlyList<InstallItem>)boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Item).ToList());
        deny.Click += (_, _) => Close(null);

        SetBody(new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock
                {
                    Text = removing ? Loc.Plural("install_approval.intro_remove", items.Count) : Loc.Plural("install_approval.intro", items.Count),
                    TextWrapping = TextWrapping.Wrap,
                },
                new ScrollViewer { MaxHeight = 360, Content = list },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { deny, approve },
                },
            },
        });
    }

    private static string ActionLabel(string action) => action switch
    {
        "update" => Loc.T("install_approval.action_update"),
        "remove" => Loc.T("install_approval.action_remove"),
        _ => Loc.T("install_approval.action_install"),
    };

    private static string StoreLabel(string store) => store switch
    {
        "plugins" => Loc.T("install_approval.store_plugin"),
        "packs" => Loc.T("install_approval.store_pack"),
        _ => Loc.T("install_approval.store_skill"),
    };

    private static string KindLabel(InstallItem item) => item.Kind.Length == 0 ? "" : item.Store switch
    {
        "plugins" => DownloadLabels.PluginKind(item.Kind),
        "packs" => DownloadLabels.PackKind(item.Kind),
        _ => DownloadLabels.SkillKind(item.Kind),
    };

    private static string SourceLabel(InstallItem item) =>
        item.Store == "skills" ? Loc.T("install_approval.source_skills") : item.Source;

    private static void AutomationName(Control c, string name) => Avalonia.Automation.AutomationProperties.SetName(c, name);
}
