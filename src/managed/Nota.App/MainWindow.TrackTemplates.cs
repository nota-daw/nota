// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Linq;
using System.Threading.Tasks;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public partial class MainWindow
{
    internal void ConnectTemplates(ITrackTemplateStore store, MainWindowViewModel vm) =>
        Timeline.Templates.Connect(this, Timeline, store, vm);
}

internal sealed partial class TrackTemplateController
{
    private ITrackTemplateStore? _templates;
    private MainWindow _owner = null!;
    private MainWindowViewModel? _vm;
    private ArrangementView Timeline = null!;

    internal void Connect(MainWindow owner, ArrangementView timeline, ITrackTemplateStore store, MainWindowViewModel vm)
    {
        _vm = vm;
        _owner = owner;
        Timeline = timeline;
        var browser = vm.Browser;
        _templates = store;
        InsertTemplateRequested += Insert;
        SaveTemplateRequested += async ids =>
        {
            long generation = store.ProjectGeneration;
            if (await ReloadTemplates(store, browser) is not { } tree || generation != store.ProjectGeneration) return;
            var dialog = new TrackTemplateDialog(store, tree, ids);
            if (await dialog.ShowDialog<SaveTrackTemplate?>(owner) is { } request)
                ReportTemplateError(await store.SaveAsync(request with { ProjectGeneration = generation }, default));
            await ReloadTemplates(store, browser);
        };
        _ = ReloadTemplates(store, browser);
    }

    private async Task<TrackTemplateCatalogue?> ReloadTemplates(ITrackTemplateStore store, BrowserViewModel browser)
    {
        var result = await store.ListAsync(default);
        if (result is TemplateResult<TrackTemplateCatalogue>.Success success)
        {
            TemplateRoot = browser.SetTemplates(success.Value, store.LibraryDirectory);
            return success.Value;
        }
        ReportTemplateError(result);
        return null;
    }

    internal static ConfirmWindow ConfirmDelete(BrowserItem item, bool project) =>
        item.TemplateFolder.HasValue
            ? new ConfirmWindow(Loc.T("track_templates.delete_folder"), Loc.F("track_templates.delete_contents", item.Name),
                Loc.T("common.delete"), Loc.T("common.cancel"))
            : new ConfirmWindow(project ? Loc.T("main.browser.delete_project") : Loc.T("main.browser.delete_preset"),
                Loc.F("main.browser.move_to_the_trash", item.Name), Loc.T("common.delete"), Loc.T("common.cancel"));

    internal async Task RevealAsync(BrowserItem item)
    {
        if (_templates is null) return;
        var result = item.TemplateFolder is { } folder
            ? await _templates.LocateFolderAsync(folder.Id)
            : await _templates.LocateAsync(item.Template!.Value);
        if (result is TemplateResult<string>.Success success) MainWindow.RevealInFileManager(success.Value);
        else ReportTemplateError(result);
    }

    internal async Task<bool> DeleteAsync(BrowserItem item, System.Func<string, bool> trash)
    {
        if (_templates is null || _vm is null) return false;
        var result = item.TemplateFolder is { } folder
            ? await _templates.DeleteFolderAsync(folder.Id, folder.Snapshot, trash)
            : await _templates.DeleteAsync(item.Template!.Value, trash);
        await ReloadTemplates(_templates, _vm.Browser);
        return result is TemplateResult<bool>.Success { Value: true };
    }

    private void ReportTemplateError<T>(TemplateResult<T> result)
    {
        if (result is TemplateResult<T>.Failure failure && _vm is not null)
            _vm.StatusText = Loc.F("track_templates.failure", failure.Error.Resource ?? failure.Error.Kind.ToString());
    }

    internal async void Insert(TemplateRevision key, int anchor)
    {
        if (_templates is null) return;
        TemplatePlacement placement = anchor > 0 ? new TemplatePlacement.Header(anchor) : new TemplatePlacement.Append();
        var result = await _templates.InsertAsync(key, placement, default, paths =>
            new ConfirmWindow(Loc.T("track_templates.missing_title"), Loc.T("track_templates.missing_prompt"),
                Loc.T("track_templates.continue"), Loc.T("common.cancel"), string.Join("\n", paths))
                .ShowDialog<bool>(_owner));
        if (result is TemplateResult<TemplateInsertion>.Failure { Error.Kind: TemplateFailure.Cancelled }) return;
        if (result is TemplateResult<TemplateInsertion>.Success success)
        {
            Timeline.FinishTrackInsertion(success.Value.TrackIds.ToArray());
            if (success.Value.Warnings.Count > 0 && _vm is not null)
                _vm.StatusText = Loc.F("track_templates.routes", string.Join(", ", success.Value.Warnings));
        }
        else ReportTemplateError(result);
    }
}
