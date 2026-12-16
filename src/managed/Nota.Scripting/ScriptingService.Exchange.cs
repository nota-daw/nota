// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sharing user tools (specs/127 US9): export one to a .notatool file, import one into the
// library (untrusted until allowed, FR-014), and the choice a project's embedded copy offers
// when the library has the same tool with other text: Update library or Update project,
// never made silently (FR-031).

using Nota.Application;
using Nota.Scripting.Library;
using Nota.Scripting.Model;

namespace Nota.Scripting;

public sealed partial class ScriptingService
{
    /// <summary>Write an item to a tool file; the error, or null.</summary>
    public static string? Export(ScriptItem item, string path)
    {
        try { File.WriteAllText(path, ScriptExchange.ToJson(item)); return null; }
        catch (IOException e) { return e.Message; }
        catch (UnauthorizedAccessException e) { return e.Message; }
    }

    /// <summary>Read a tool file into the library: a new id when one is taken, a unique name.
    /// It is not allowed: it declares nothing until the user allows it.</summary>
    public (ScriptItem? Item, string? Error) Import(string path)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException e) { return (null, e.Message); }
        catch (UnauthorizedAccessException e) { return (null, e.Message); }
        var (item, error) = ScriptExchange.Read(text);
        if (item is null) return (null, error);
        if (Find(item.Id) is not null) item.Id = Guid.NewGuid();
        item.Name = UniqueName(item.Name);
        try { _library.Save(item); }
        catch (IOException e) { return (null, e.Message); }
        catch (UnauthorizedAccessException e) { return (null, e.Message); }
        lock (_gate) _items.Add(item);
        Redeclare(item);
        Changed?.Invoke();
        return (item, null);
    }

    /// <summary>The library's copy of a project item when its text differs; null when there
    /// is none or it is the same.</summary>
    public ScriptItem? LibraryTwin(ScriptItem item)
    {
        if (item.Origin != ScriptOrigin.Project) return null;
        lock (_gate)
            return _items.FirstOrDefault(i => i.Id == item.Id && i.Origin == ScriptOrigin.Library && i.Source != item.Source);
    }

    /// <summary>Update library: the project's text replaces the library copy's.</summary>
    public void UpdateLibrary(ScriptItem item)
    {
        if (LibraryTwin(item) is not { } twin) return;
        twin.Source = item.Source;
        twin.Kind = item.Kind;
        twin.Version = Math.Max(twin.Version, item.Version) + 1;
        _library.Save(twin);
        Redeclare(twin);   // its tool, inputs and listeners come from the new text
        Changed?.Invoke();
    }

    /// <summary>Update project: the library copy's text replaces the project's.</summary>
    public void UpdateProject(ScriptItem item)
    {
        if (LibraryTwin(item) is not { } twin) return;
        item.Source = twin.Source;
        item.Kind = twin.Kind;
        item.Version = Math.Max(twin.Version, item.Version) + 1;
        Redeclare(item);
        Changed?.Invoke();
    }

    // ---- IToolSharing: the same, by id, for the Scripts panel --------------------------------

    public string ToolFileExtension => ScriptExchange.Extension;

    public string? ExportTool(Guid id, string path) => Find(id) is { } item ? Export(item, path) : Nota.Application.Localization.Loc.T("library.device.gone");

    public (ISharedTool? Tool, string? Error) ImportTool(string path) => Import(path);

    public bool LibraryDiffers(Guid id) => Find(id) is { } item && LibraryTwin(item) is not null;

    public void UpdateLibrary(Guid id) { if (Find(id) is { } item) UpdateLibrary(item); }

    public void UpdateProject(Guid id) { if (Find(id) is { } item) UpdateProject(item); }
}
