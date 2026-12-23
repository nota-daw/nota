// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Preferences → Downloads → Skills (specs/143 T038): the skills in the Nota skill registry —
// reference notes for agents on devices, plug-ins, genres and workflows — with Install, Update
// and Remove. Installs run as Downloads jobs (DownloadJobs, source 4), so the dock and the
// status bar show them like any other download. Removing a downloaded device skill brings back
// the one built into Nota.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>The Skills page; one per Preferences window, which keeps its filter and search.</summary>
internal sealed class SkillsPage
{
    private static Func<ISkillStore>? _store;

    /// <summary>Set once by the composition root; without it (previews) the page is empty.</summary>
    // Nota brings the device, genre and workflow skills itself: whether it has one, by id, at this
    // version or newer. There is nothing to install until the registry has a newer one.
    private static Func<string, string, bool> _builtIn = (_, _) => false;

    internal static void Use(Func<ISkillStore> store, Func<string, string, bool>? builtIn = null) =>
        (_store, _builtIn) = (store, builtIn ?? _builtIn);

    private static DownloadJobs Jobs => DownloadJobs.Shared;
    private const int SkillsSource = 4;
    private static readonly string[] SkillFilters =
    {
        Loc.T("preferences.all"), Loc.T("preferences.skills.devices"), Loc.T("preferences.plug_ins"),
        Loc.T("preferences.skills.genres"), Loc.T("preferences.skills.workflows"), Loc.T("preferences.installed"),
    };

    private ISkillStore? _skills;
    private SkillRegistryListing? _skillListing;
    private string? _skillMessage;
    private int _skillFilter;
    private string _skillSearch = "";

    internal (Control? Toolbar, Control Body) Build()
    {
        if ((_skills ??= _store?.Invoke()) is not { } skills) return (null, new StackPanel());
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new List<ToggleButton>();
        var list = new StackPanel();
        var status = PreferencesWindow.Caption("", muted: true);
        var refresh = new Button { Content = Loc.T("preferences.refresh"), Classes = { "ghost" }, Height = 30, FontSize = 11, Padding = new Thickness(12, 0), Foreground = NotaPalette.TextSecondary };
        ToolTip.SetTip(refresh, Loc.T("preferences.reload_the_registry"));

        void Render()
        {
            var installed = skills.Installed.ToDictionary(i => i.Id);
            status.Text = _skillMessage ?? (_skillListing is { Stale: true } ? Loc.T("preferences.skills.offline") : "");
            list.Children.Clear();
            var rows = SkillRows(installed);
            if (_skillListing is null && rows.Count == 0) return;
            var q = _skillSearch.Trim();
            var shown = rows
                .Where(s => SkillMatches(s, _skillFilter, installed))
                .Where(s => q.Length == 0 || s.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                            || s.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
                            || s.Summary.Contains(q, StringComparison.OrdinalIgnoreCase)
                            || s.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)))
                .Select(s => (Control)SkillRow(s, installed.GetValueOrDefault(s.Id)))
                .ToList();
            if (shown.Count == 0)
                shown.Add(new TextBlock
                {
                    Text = _skillFilter == 5 && q.Length == 0 ? Loc.T("preferences.skills.nothing_installed") : Loc.T("preferences.nothing_matches"),
                    FontSize = 11, Foreground = NotaPalette.TextTertiary, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(28),
                });
            list.Children.Add(PreferencesWindow.Table(shown));
        }

        CancellationTokenSource? request = null;
        async Task Load(bool fresh)
        {
            using var load = new CancellationTokenSource();
            request?.Cancel();
            request = load;
            refresh.IsEnabled = false;
            _skillMessage = _skillListing is null ? Loc.T("preferences.skills.loading") : null;
            Render();
            try
            {
                _skillListing = await skills.FetchAsync(fresh, load.Token);
                _skillMessage = null;
            }
            catch (StoreException ex) { if (!load.IsCancellationRequested) _skillMessage = ex.Message; }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(request, load))
                {
                    request = null;
                    refresh.IsEnabled = true;
                }
            }
            if (!load.IsCancellationRequested) Render();
        }
        refresh.Click += (_, _) => _ = Load(fresh: true);

        for (int i = 0; i < SkillFilters.Length; i++)
        {
            int idx = i;
            var b = new ToggleButton { Classes = { "seg" }, FontSize = 11, IsChecked = i == _skillFilter, Content = SkillFilters[i] };
            b.Click += (_, _) =>
            {
                for (int k = 0; k < segs.Count; k++) segs[k].IsChecked = k == idx;
                _skillFilter = idx;
                Render();
            };
            segs.Add(b);
            strip.Children.Add(b);
        }
        var search = new TextBox { PlaceholderText = Loc.T("preferences.search"), Text = _skillSearch, Classes = { "search" }, FontSize = 11 };
        search.TextChanged += (_, _) => { _skillSearch = search.Text ?? ""; Render(); };

        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        toolbar.Children.Add(new Border { Classes = { "segmented" }, Child = strip });
        var searchField = PreferencesWindow.SearchField(search, double.PositiveInfinity);
        searchField.MinWidth = 140;
        Grid.SetColumn(searchField, 1); toolbar.Children.Add(searchField);
        Grid.SetColumn(refresh, 2); toolbar.Children.Add(refresh);

        var body = new StackPanel
        {
            Spacing = 14,
            Children = { status, list, PreferencesWindow.Caption(Loc.F("preferences.installed_to", skills.SkillsDir)) },
        };
        void Changed() => Avalonia.Threading.Dispatcher.UIThread.Post(Render);
        body.AttachedToVisualTree += (_, _) =>
        {
            Jobs.Changed += Changed;
            skills.Changed += Changed;
            _ = Load(fresh: false);
        };
        body.DetachedFromVisualTree += (_, _) =>
        {
            Jobs.Changed -= Changed;
            skills.Changed -= Changed;
            request?.Cancel();
        };
        return (toolbar, body);
    }

    // The registry's skills, then downloaded ones it no longer lists (withdrawn, renamed, or the list
    // can't be read): those are still in use, so they stay visible and removable.
    private List<RegistrySkill> SkillRows(IReadOnlyDictionary<string, InstalledSkill> installed)
    {
        var rows = _skillListing?.Skills.ToList() ?? [];
        var listed = rows.Select(s => s.Id).ToHashSet();
        rows.AddRange(installed.Values.Where(i => !listed.Contains(i.Id)).OrderBy(i => i.Id, StringComparer.Ordinal)
            .Select(i => new RegistrySkill(i.Id, i.Kind, i.Version, i.Title.Length > 0 ? i.Title : i.Id, i.Summary, [],
                default, [], [], i.License, "", "", i.Size, i.Sha256)));
        return rows;
    }

    private static bool SkillMatches(RegistrySkill s, int filter, IReadOnlyDictionary<string, InstalledSkill> installed) => filter switch
    {
        1 => s.Kind == "device",
        2 => s.Kind == "plugin",
        3 => s.Kind == "genre",
        4 => s.Kind == "workflow",
        5 => installed.ContainsKey(s.Id),
        _ => true,
    };

    private Control SkillRow(RegistrySkill s, InstalledSkill? inst)
    {
        var text = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = s.Title, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextPrimary, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = DownloadLabels.SkillKind(s.Kind), FontSize = 8.5, FontFamily = NotaFonts.ValuesFamily, Foreground = NotaPalette.TextMuted, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
                new TextBlock { Text = string.Join(" · ", new[] { s.Id, s.Version, s.License, s.Size > 0 ? NotaNum.Bytes(s.Size) : "" }.Where(x => x.Length > 0)), FontSize = 9, FontFamily = NotaFonts.ValuesFamily, Foreground = NotaPalette.TextTertiary },
                new TextBlock { Text = s.Summary, FontSize = 11, LineHeight = 18, Foreground = NotaPalette.TextSecondary, TextWrapping = TextWrapping.Wrap },
            },
        };

        string key = "skill:" + s.Id;
        bool busy = Jobs.BusyId is not null;
        var actions = new StackPanel { Spacing = 8, MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        if (Jobs.BusyId == key)
            actions.Children.Add(PreferencesWindow.StoreButton(inst is null ? Loc.T("preferences.installing") : Loc.T("preferences.working"), enabled: false, () => { }));
        else if (inst is null && _builtIn(s.Id, s.Version))
            actions.Children.Add(new TextBlock { Text = Loc.T("preferences.skills.built_in"), FontSize = 10, Foreground = NotaPalette.TextTertiary, HorizontalAlignment = HorizontalAlignment.Right });
        else if (inst is null)
            actions.Children.Add(PreferencesWindow.StoreButton(Loc.T("preferences.install"), enabled: !busy, () => InstallSkill(s)));
        else
        {
            if (inst.Version != s.Version)
                actions.Children.Add(PreferencesWindow.StoreButton(Loc.F("preferences.update_to", s.Version), enabled: !busy, () => InstallSkill(s)));
            else
                actions.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, Height = 26, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { PreferencesWindow.Dot(NotaPalette.Accent), new TextBlock { Text = Loc.T("preferences.installed"), FontSize = 10, FontWeight = FontWeight.Medium, Foreground = NotaPalette.Accent, VerticalAlignment = VerticalAlignment.Center } },
                });
            actions.Children.Add(PreferencesWindow.StoreLink(Loc.T("preferences.remove"), null, busy ? null : () => RemoveSkill(s)));
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Margin = new Thickness(16, 14, 14, 14) };
        grid.Children.Add(text);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);
        return grid;
    }

    private void InstallSkill(RegistrySkill s) =>
        Jobs.Install("skill:" + s.Id, SkillsSource, s.Title, s.Size, new StoreProgress(0, Loc.F("preferences.downloading", s.Title)),
            (progress, ct) => _skills!.InstallAsync(s, progress, ct),
            () => Task.FromResult(Loc.F("preferences.skills.installed_line", s.Title, s.Version)));

    private void RemoveSkill(RegistrySkill s) =>
        Jobs.Remove("skill:" + s.Id, SkillsSource, Loc.F("preferences.skills.removing", s.Title), () =>
        {
            _skills!.Remove(s.Id);
            return Task.FromResult(Loc.F("preferences.skills.removed_line", s.Title));
        });
}
