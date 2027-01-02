// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using Nota.Application;

namespace Nota.Infrastructure;

internal sealed class TemplateLibrary(string root)
{
    private string Index => Path.Combine(root, "catalogue.json");
    public string DirectoryFor(Guid id) => Path.Combine(root, id.ToString("N"));

    public TrackTemplateCatalogue Read()
    {
        if (!File.Exists(Index)) return new([], []);
        var tree = JsonSerializer.Deserialize<TrackTemplateCatalogue>(File.ReadAllBytes(Index))
            ?? throw new InvalidDataException();
        var parents = tree.Folders.ToDictionary(f => f.Id, f => f.Parent);
        if (parents.ContainsKey(Guid.Empty)) throw new InvalidDataException();
        foreach (var folder in tree.Folders)
        {
            var id = folder.Id;
            var seen = new HashSet<Guid>();
            while (id != Guid.Empty)
            {
                if (!seen.Add(id) || !parents.TryGetValue(id, out id)) throw new InvalidDataException();
            }
        }
        foreach (var entry in tree.Entries) CheckFolder(tree, entry.Folder);
        return tree;
    }

    private static void CheckFolder(TrackTemplateCatalogue tree, Guid id)
    {
        if (id != Guid.Empty && !tree.Folders.Any(f => f.Id == id)) throw new InvalidDataException();
    }

    private void Publish(TrackTemplateCatalogue tree)
    {
        Directory.CreateDirectory(root);
        string temp = Path.Combine(root, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(tree));
            File.Move(temp, Index, true);
        }
        finally { File.Delete(temp); }
    }

    public FileStream AcquireReader() => Acquire(FileAccess.Read, FileShare.Read);
    private FileStream AcquireWriter() => Acquire(FileAccess.Write, FileShare.None);

    private FileStream Acquire(FileAccess access, FileShare share)
    {
        Directory.CreateDirectory(root);
        try { return new FileStream(Path.Combine(root, "catalogue.lock"), FileMode.OpenOrCreate, access, share); }
        catch (IOException ex) when (OperatingSystem.IsWindows()
            ? (ex.HResult & 0xffff) == 32 : ex.HResult is 11 or 35)
        {
            // Windows sharing violation or Unix EWOULDBLOCK.
            throw new TemplateBusyException(ex);
        }
    }

    private string FolderPath(TrackTemplateCatalogue tree, Guid id)
    {
        var parts = new Stack<string>();
        while (id != Guid.Empty)
        {
            var folder = tree.Folders.SingleOrDefault(f => f.Id == id) ?? throw new StaleTemplateException();
            string label = new(folder.Name.Where(char.IsLetterOrDigit).Take(24).ToArray());
            parts.Push($"{label}-{id:N}");
            id = folder.Parent;
        }
        string path = root;
        foreach (var part in parts)
        {
            path = Path.Combine(path, part);
            if (Directory.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException(path);
        }
        return path;
    }

    private string EntryPath(TrackTemplateCatalogue tree, TemplateRevision key)
    {
        var entry = tree.Entries.SingleOrDefault(e => e.Key == key) ?? throw new StaleTemplateException();
        return Path.Combine(FolderPath(tree, entry.Folder), key.Revision.ToString("N"));
    }

    public TrackTemplateCatalogue List()
    {
        using var writer = AcquireWriter();
        var tree = Read();
        foreach (var marker in Directory.EnumerateFiles(root, "*.retired"))
        {
            var ids = Path.GetFileNameWithoutExtension(marker).Split('.');
            if (ids.Length == 2 && Guid.TryParseExact(ids[0], "N", out var folder) &&
                Guid.TryParseExact(ids[1], "N", out var revision))
                Retire(tree, folder, revision);
        }
        // Older catalogues grouped entries virtually, with every revision directly under root.
        foreach (var folder in tree.Folders) Directory.CreateDirectory(FolderPath(tree, folder.Id));
        foreach (var entry in tree.Entries.Where(e => e.Folder != Guid.Empty))
        {
            string legacy = DirectoryFor(entry.Key.Revision);
            if (Directory.Exists(legacy)) Directory.Move(legacy, EntryPath(tree, entry.Key));
        }
        return tree;
    }

    public string LocateFolder(Guid id)
    {
        var path = FolderPath(Read(), id);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        return path;
    }

    public bool DeleteFolder(Guid id, TrackTemplateCatalogue expected, Func<string, bool> trash)
    {
        using var writer = AcquireWriter();
        var tree = Read();
        if (id == Guid.Empty || !tree.Folders.SequenceEqual(expected.Folders) ||
            !tree.Entries.SequenceEqual(expected.Entries)) throw new StaleTemplateException();
        string path = FolderPath(tree, id);
        var ids = new HashSet<Guid> { id };
        var queue = new Queue<Guid>();
        queue.Enqueue(id);
        while (queue.TryDequeue(out var parent))
            foreach (var child in tree.Folders.Where(f => f.Parent == parent))
                if (ids.Add(child.Id)) queue.Enqueue(child.Id);
        // Explorer exposes these directories. Do not recursively trash unrelated files
        // someone has placed alongside a template or a folder.
        var folders = ids.Select(i => FolderPath(tree, i)).ToHashSet();
        foreach (string folder in folders.Where(Directory.Exists))
        {
            foreach (string child in Directory.EnumerateFileSystemEntries(folder))
            {
                if (File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint)) return false;
                if (folders.Contains(child)) continue;
                if (!Guid.TryParseExact(Path.GetFileName(child), "N", out _) ||
                    !File.Exists(Path.Combine(child, "template.json"))) return false;
            }
        }
        var remaining = tree with
        {
            Folders = tree.Folders.Where(f => !ids.Contains(f.Id)).ToArray(),
            Entries = tree.Entries.Where(e => !ids.Contains(e.Folder)).ToArray()
        };
        return Remove(tree, remaining, path, trash);
    }

    public string Locate(TemplateRevision key)
    {
        var path = EntryPath(Read(), key);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        return path;
    }

    public bool Delete(TemplateRevision key, Func<string, bool> trash)
    {
        using var writer = AcquireWriter();
        var tree = Read();
        if (!tree.Entries.Any(e => e.Key == key)) throw new StaleTemplateException();
        var remaining = tree.Entries.Where(e => e.Key != key).ToArray();
        if (remaining.Any(e => e.Key.Revision == key.Revision)) throw new InvalidDataException();
        // Never follow media references. Only the revision directory belongs to this entry.
        return Remove(tree, tree with { Entries = remaining }, EntryPath(tree, key), trash);
    }

    private bool Remove(TrackTemplateCatalogue tree, TrackTemplateCatalogue remaining, string path, Func<string, bool> trash)
    {
        Publish(remaining);
        bool removed = false;
        try
        {
            removed = !Directory.Exists(path) || trash(path);
            return removed;
        }
        finally
        {
            if (!removed) Publish(tree);
        }
    }

    public TemplateFolder AddFolder(Guid parent, string name)
    {
        using var writer = AcquireWriter();
        var tree = Read();
        CheckFolder(tree, parent);
        var folder = new TemplateFolder(Guid.NewGuid(), parent, TemplateNames.Normalize(name));
        if (tree.Folders.Any(f => f.Parent == parent && TemplateNames.Same(f.Name, name)))
            throw new ArgumentException(nameof(name));
        var updated = tree with { Folders = [.. tree.Folders, folder] };
        Directory.CreateDirectory(FolderPath(updated, folder.Id));
        Publish(updated);
        return folder;
    }

    public TrackTemplateEntry Commit(SaveTrackTemplate request, Guid revision, Func<bool> currentProject)
    {
        using var writer = AcquireWriter();
        var tree = Read();
        CheckFolder(tree, request.Folder);
        string name = TemplateNames.Normalize(request.Name);
        var old = tree.Entries.SingleOrDefault(e => e.Folder == request.Folder && TemplateNames.Same(name, e.Name));
        if (old?.Key != request.Replace) throw new StaleTemplateException();
        var key = new TemplateRevision(old?.Key.Entry ?? Guid.NewGuid(), revision);
        var entry = new TrackTemplateEntry(key, request.Folder, name);
        var updated = tree with { Entries = [.. tree.Entries.Where(e => e != old), entry] };
        string staged = DirectoryFor(revision);
        string destination = EntryPath(updated, key);
        if (request.Folder != Guid.Empty) Directory.Move(staged, destination);
        try
        {
            if (!currentProject()) throw new StaleTemplateException();
            Publish(updated);
        }
        catch
        {
            if (request.Folder != Guid.Empty) Directory.Move(destination, staged);
            throw;
        }
        if (old is not null) Retire(updated, old.Folder, old.Key.Revision);
        return entry;
    }

    // Publication has succeeded. A Windows decoder may still hold an audio file
    // open, so keep a retry marker outside the partially removed directory.
    private void Retire(TrackTemplateCatalogue tree, Guid folder, Guid revision)
    {
        if (tree.Entries.Any(e => e.Key.Revision == revision)) return;
        string marker = Path.Combine(root, $"{folder:N}.{revision:N}.retired");
        try
        {
            if (folder == Guid.Empty || tree.Folders.Any(f => f.Id == folder))
            {
                string path = Path.Combine(FolderPath(tree, folder), revision.ToString("N"));
                if (Directory.Exists(path))
                {
                    if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return;
                    using (new FileStream(marker, FileMode.OpenOrCreate, FileAccess.Write)) { }
                    Directory.Delete(path, true);
                }
            }
            File.Delete(marker);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

internal sealed class TemplateBusyException(IOException cause) : IOException(cause.Message, cause) { }
internal sealed class StaleTemplateException : Exception { }
