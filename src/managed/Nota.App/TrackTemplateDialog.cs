// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Nota.Presentation;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class TrackTemplateDialog : NotaWindow
{
    private readonly ComboBox _folders = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _name = new() { Classes = { "field" }, PlaceholderText = Loc.T("track_templates.name") };
    private readonly CheckBox _content = new() { Content = Loc.T("track_templates.include") };
    private readonly CheckBox _copy = new() { Content = Loc.T("track_templates.copy"), IsChecked = true };
    private readonly TextBlock _error = new();
    private readonly TrackTemplateSaveModel _model;
    private readonly ITrackTemplateStore _store;

    public TrackTemplateDialog(ITrackTemplateStore store, TrackTemplateCatalogue catalogue, int[] ids)
    {
        _model = new(catalogue, ids);
        _store = store;
        Title = Loc.T("track_templates.save");
        Width = 390;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.BgApp;
        RefreshFolders(Guid.Empty);
        var create = new Button { Content = Loc.T("track_templates.folder") };
        create.Click += async (_, _) => await AddFolder();
        var save = new Button { Content = Loc.T("track_templates.submit"), IsDefault = true, Classes = { "primary" } };
        save.Click += async (_, _) => await Accept();
        var cancel = new Button { Content = Loc.T("common.cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        SetBody(new StackPanel
        {
            Margin = new Thickness(20), Spacing = 10,
            Children =
            {
                _name, _folders, create, _content, _copy, _error,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } }
            }
        });
        Opened += (_, _) => _name.Focus();
    }

    private Guid ParentId => (_folders.SelectedItem as FolderChoice)?.Id ?? Guid.Empty;
    private sealed record FolderChoice(Guid Id, string Path)
    {
        public override string ToString() => Path;
    }

    private void RefreshFolders(Guid selected)
    {
        var rows = _model.Choices(Loc.T("track_templates.title"))
            .Select(row => new FolderChoice(row.Id, row.Path)).ToList();
        _folders.ItemsSource = rows;
        _folders.SelectedItem = rows.First(r => r.Id == selected);
    }

    private async System.Threading.Tasks.Task AddFolder()
    {
        var title = Loc.T("track_templates.folder");
        if (await new TextPromptWindow(title, title).ShowDialog<string?>(this) is not { } name) return;
        var result = await _store.CreateFolderAsync(ParentId, name, default);
        if (result is TemplateResult<TemplateFolder>.Success success)
        {
            _model.Add(success.Value);
            RefreshFolders(success.Value.Id);
        }
        else if (result is TemplateResult<TemplateFolder>.Failure failed) _error.Text = failed.Error.Resource;
    }

    private async System.Threading.Tasks.Task Accept()
    {
        SaveTrackTemplate request;
        try { request = _model.Request(ParentId, _name.Text ?? "", _content.IsChecked == true, _copy.IsChecked == true); }
        catch (ArgumentException) { _error.Text = Loc.T("track_templates.name"); return; }
        if (request.Replace.HasValue && !await new ConfirmWindow(Title ?? "", Loc.F("track_templates.replace", request.Name),
            Loc.T("track_templates.confirm"), Loc.T("common.cancel")).ShowDialog<bool>(this)) return;
        Close(request);
    }
}
