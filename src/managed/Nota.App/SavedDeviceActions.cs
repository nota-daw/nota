// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Saved custom devices from the main window (specs/127 T135, T137): the browser's Patch rows
// get Export… / Import device… / Delete, the palette gets Import custom device…, and the
// browser lists what is saved. Export writes a .notadevice file; an imported device stays off
// on a track until allowed; Delete moves the file to the trash.

using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Features;
using Nota.Application.Palette;
using Nota.Application.Localization;
using Nota.App.CustomDevices;
using Nota.Presentation;

namespace Nota.App;

internal sealed class SavedDeviceActions(Window owner, BrowserViewModel browser, Action<string> status, Func<string, bool> trash)
{
    private static SavedDeviceActions? _current;

    /// <summary>Called once by the main window: the browser's rows, the palette command.
    /// <paramref name="trash"/> moves a file to the trash (the main window's, for presets too).</summary>
    public static void Attach(Window owner, BrowserViewModel browser, Action<string> status, Func<string, bool> trash)
    {
        var actions = new SavedDeviceActions(owner, browser, status, trash);
        _current = actions;
        // Closing the window lets it go: the palette's handler reaches the actions through here.
        owner.Closed += (_, _) => { if (ReferenceEquals(_current, actions)) _current = null; };
        browser.SavedRows.Source = CustomDeviceUi.Saved;
    }

    /// <summary>The palette's Import custom device…, bound with the window's other commands
    /// (every listed command needs its handler when the palette checks, before Attach runs).</summary>
    public static void BindImport(CommandRegistry commands, bool scripting)
    {
        if (scripting) commands.Bind("device.importSaved", (_, _) => _ = _current?.ImportAsync());
    }

    /// <summary>The Patch row's own items, after its favorites and tags.</summary>
    public static void AddRowItems(MenuFlyout flyout, BrowserItem item)
    {
        if (!item.IsSaved || _current is not { } a) return;
        flyout.Items.Add(new Separator());
        flyout.Items.Add(MenuKit.Item(Loc.T("browser.export_device"), GlyphKind.Save, () => _ = a.ExportAsync(item)));
        flyout.Items.Add(MenuKit.Item(Loc.T("browser.import_device"), null, () => _ = a.ImportAsync()));
        flyout.Items.Add(new Separator());
        flyout.Items.Add(MenuKit.Danger(Loc.T("browser.delete"), GlyphKind.Trash, () => _ = a.DeleteAsync(item)));
    }

    public static FilePickerSaveOptions ExportOptions(string name) => new()
    {
        Title = Loc.T("main.saved_devices.export"),
        DefaultExtension = "notadevice",
        SuggestedFileName = SafeFileName(name) + ".notadevice",
        FileTypeChoices = [DeviceFileType],
    };

    private static FilePickerFileType DeviceFileType => new(Loc.T("main.saved_devices.device_file")) { Patterns = ["*.notadevice"] };

    private async Task ExportAsync(BrowserItem item)
    {
        if (CustomDeviceUi.Saved is not { } saved) return;
        var file = await owner.PickSaveFileAsync(ExportOptions(item.Name));
        if (file?.TryGetLocalPath() is not { } path) return;
        string? error = saved.Export(item.SavedId, path);
        status(error is null ? Loc.F("main.saved_devices.exported", item.Name) : Loc.F("main.saved_devices.couldnt_export", error));
    }

    private async Task ImportAsync()
    {
        if (CustomDeviceUi.Saved is not { } saved) return;
        var files = await owner.PickFilesAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("main.saved_devices.import"), AllowMultiple = false, FileTypeFilter = [DeviceFileType],
        });
        if (files.Count == 0) return;
        if (files[0].TryGetLocalPath() is not { } path) { status(Loc.T("main.files.unsupported_file_location")); return; }
        var (device, error) = saved.Import(path);
        status(device is not null ? Loc.F("main.saved_devices.imported", device.Name) : Loc.F("main.saved_devices.couldnt_import", error ?? ""));
    }

    private async Task DeleteAsync(BrowserItem item)
    {
        if (CustomDeviceUi.Saved is not { } saved || saved.FileOf(item.SavedId) is not { } path) return;
        bool ok = await new ConfirmWindow(Loc.T("main.saved_devices.delete"),
            Loc.F("main.browser.move_to_the_trash", item.Name), Loc.T("common.delete"), Loc.T("common.cancel")).ShowDialog<bool>(owner);
        if (!ok) return;
        bool done = await Task.Run(() => trash(path));
        browser.SavedRows.Refresh();
        status(done ? Loc.F("main.browser.moved_to_trash", item.Name) : Loc.F("main.browser.couldnt_delete", item.Name));
    }

    private static string SafeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length > 0 ? name : Loc.T("library.device.unnamed");
    }
}
