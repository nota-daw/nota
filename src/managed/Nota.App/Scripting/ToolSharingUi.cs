// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sharing in the Scripts panel (specs/127 T135, T136): Import… beside New script reads a
// .notatool file into the library (off until allowed); a tool's menu has Export…, and a
// project's tool whose library copy has other text offers Update library / Update project.

using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;
using Nota.App.CustomDevices;

namespace Nota.App.Scripting;

internal static class ToolSharingUi
{
    /// <summary>The picker's Import… button.</summary>
    public static Button ImportButton(Control owner, Action before, Action<string> status)
    {
        var import = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.import"), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(import, Loc.T("scripts.import_tip"));
        import.Click += (_, _) => { before(); _ = ImportAsync(owner, status); };
        return import;
    }

    /// <summary>A tool menu's sharing rows; <paramref name="updated"/> runs after its text changed.</summary>
    public static void AddItems(ContextMenu menu, ISharedTool tool, Control owner, Action<string> status, Action updated)
    {
        if (CustomDeviceUi.Tools is not { } sharing) return;
        var export = new MenuItem { Header = Loc.T("scripts.menu.export") };
        export.Click += (_, _) => _ = ExportAsync(sharing, tool, owner, status);
        menu.Items.Add(export);
        if (!sharing.LibraryDiffers(tool.Id)) return;
        menu.Items.Add(new Separator());
        var toLibrary = new MenuItem { Header = Loc.T("scripts.menu.update_library") };
        ToolTip.SetTip(toLibrary, Loc.T("scripts.menu.update_library_tip"));
        toLibrary.Click += (_, _) => sharing.UpdateLibrary(tool.Id);
        var toProject = new MenuItem { Header = Loc.T("scripts.menu.update_project") };
        ToolTip.SetTip(toProject, Loc.T("scripts.menu.update_project_tip"));
        toProject.Click += (_, _) => { sharing.UpdateProject(tool.Id); updated(); };
        menu.Items.Add(toLibrary);
        menu.Items.Add(toProject);
    }

    private static FilePickerFileType FileType(IToolSharing sharing) =>
        new(Loc.T("scripts.tool_file")) { Patterns = ["*" + sharing.ToolFileExtension] };

    private static async Task ExportAsync(IToolSharing sharing, ISharedTool tool, Control owner, Action<string> status)
    {
        if (TopLevel.GetTopLevel(owner) is not { } top) return;
        var file = await top.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("scripts.export_title"),
            DefaultExtension = sharing.ToolFileExtension.TrimStart('.'),
            SuggestedFileName = tool.Name + sharing.ToolFileExtension,
            FileTypeChoices = [FileType(sharing)],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        string? error = sharing.ExportTool(tool.Id, path);
        status(error is null ? Loc.F("scripts.exported", tool.Name) : Loc.F("scripts.couldnt_export", error));
    }

    private static async Task ImportAsync(Control owner, Action<string> status)
    {
        if (CustomDeviceUi.Tools is not { } sharing || TopLevel.GetTopLevel(owner) is not { } top) return;
        var files = await top.PickFilesAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("scripts.import_title"), AllowMultiple = false, FileTypeFilter = [FileType(sharing)],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        var (tool, error) = sharing.ImportTool(path);
        status(tool is null ? Loc.F("scripts.couldnt_import", error ?? "") : Loc.F("scripts.imported", tool.Name));
    }
}
