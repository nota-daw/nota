// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation;

/// <summary>Only the latest directory read can replace the visible file list.
/// Navigation and publication run on the UI thread. A running file system read
/// may finish even after cancellation.</summary>
public sealed class FolderListing
{
    private CancellationTokenSource? _current;
    public void Cancel() => _current?.Cancel();

    public async Task RefreshAsync(
        Func<CancellationToken, Task<(List<BrowserItem> Rows, BrowseListState State)>> read,
        Action<List<BrowserItem>, BrowseListState> publish)
    {
        Cancel();
        using var request = new CancellationTokenSource();
        _current = request;
        try
        {
            var listed = await read(request.Token);
            if (!request.IsCancellationRequested) publish(listed.Rows, listed.State);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally
        {
            if (_current == request) _current = null;
        }
    }

    // One folder's usable entries (worker thread): subfolders, then audio + MIDI files,
    // each by name; hidden entries skipped. The Computer level lists the volumes.
    internal static (List<BrowserItem> Rows, BrowseListState State) Read(string location, Func<string, bool> supported)
    {
        var rows = new List<BrowserItem>();
        if (location.Length == 0)
        {
            foreach (var (label, path) in Nota.Application.Browser.FileBrowseState.Volumes())
                rows.Add(new BrowserItem { Name = label, Kind = BrowserItemKind.Folder, Sub = "", Tip = path, Path = path, Depth = 0, IsVolume = true });
            return (rows, BrowseListState.Ok);
        }
        var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        try
        {
            if (!Directory.Exists(location)) return (rows, BrowseListState.Unreadable);
            foreach (var d in Directory.EnumerateDirectories(location, "*", opts).OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                rows.Add(new BrowserItem { Name = Path.GetFileName(d), Kind = BrowserItemKind.Folder, Sub = "", Path = d, Depth = 0 });
            // Every file is listed; what Nota can't add is marked so the view fades it (spec 092).
            foreach (var f in Directory.EnumerateFiles(location, "*", opts).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
            {
                long size;
                try { size = new FileInfo(f).Length; } catch { size = 0; }
                rows.Add(SoundFontRows.FileRow(f, 0, size) ?? new BrowserItem
                {
                    Name = Path.GetFileName(f),
                    Kind = !supported(f) ? BrowserItemKind.OtherFile
                         : Nota.Application.Midi.MidiFileReader.IsMidiFile(f) ? BrowserItemKind.MidiFile : BrowserItemKind.Sample,
                    Sub = "",
                    Path = f,
                    Depth = 0,
                    Size = size,
                });
            }
        }
        catch (UnauthorizedAccessException) { return (new List<BrowserItem>(), BrowseListState.Unreadable); }
        catch (IOException) { return (new List<BrowserItem>(), BrowseListState.Unreadable); }
        return (rows, rows.Count == 0 ? BrowseListState.Empty : BrowseListState.Ok);
    }
}
