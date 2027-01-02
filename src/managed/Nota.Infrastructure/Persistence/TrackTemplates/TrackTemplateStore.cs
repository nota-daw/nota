// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using Nota.Application;
using Nota.Engine;

namespace Nota.Infrastructure;

public sealed class TrackTemplateStore(ProjectTarget target, string root, Func<string?>? projectDirectory = null,
    Func<IProjectCustomDevices?>? customDevices = null)
    : ITrackTemplateStore
{
    public long ProjectGeneration => target.Tracks.ProjectGeneration;
    public string LibraryDirectory { get; } = root;
    private readonly TemplateLibrary _library = new(root);
    private const string Metadata = "template.json";

    // Only retry failures to acquire a lease, before any mutation. Never hold a
    // worker or the UI thread while waiting for another operation to finish.
    private static async Task<T> LibraryWork<T>(Func<T> action, CancellationToken cancellation = default)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        for (int delay = 10; ; delay = Math.Min(delay * 2, 250))
        {
            try { return await Task.Run(action, cancellation).ConfigureAwait(false); }
            catch (TemplateBusyException) when (elapsed.Elapsed < TimeSpan.FromMinutes(2))
            {
                await Task.Delay(delay, cancellation).ConfigureAwait(false);
            }
        }
    }

    private static async Task<TemplateResult<T>> Try<T>(Func<Task<T>> action)
    {
        try { return new TemplateResult<T>.Success(await action()); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var kind = ex switch
            {
                OperationCanceledException => TemplateFailure.Cancelled,
                StaleTemplateException => TemplateFailure.Stale,
                TemplateCapacityException => TemplateFailure.Capacity,
                FileNotFoundException or DirectoryNotFoundException => TemplateFailure.MissingDependency,
                IOException or UnauthorizedAccessException => TemplateFailure.Storage,
                _ => TemplateFailure.Invalid
            };
            return new TemplateResult<T>.Failure(new(kind, ex.Message));
        }
    }

    public Task<TemplateResult<TrackTemplateCatalogue>> ListAsync(CancellationToken cancellation) =>
        Try(() => LibraryWork(_library.List, cancellation));

    public Task<TemplateResult<string>> LocateFolderAsync(Guid id) =>
        Try(() => LibraryWork(() => _library.LocateFolder(id)));

    public Task<TemplateResult<bool>> DeleteFolderAsync(Guid id, TrackTemplateCatalogue expected, Func<string, bool> trash) =>
        Try(() => LibraryWork(() => _library.DeleteFolder(id, expected, trash)));

    public Task<TemplateResult<string>> LocateAsync(TemplateRevision key) =>
        Try(() => LibraryWork(() => _library.Locate(key)));

    public Task<TemplateResult<bool>> DeleteAsync(TemplateRevision key, Func<string, bool> trash) =>
        Try(() => LibraryWork(() => _library.Delete(key, trash)));

    public Task<TemplateResult<TemplateFolder>> CreateFolderAsync(Guid parent, string name, CancellationToken cancellation) =>
        Try(() => LibraryWork(() => _library.AddFolder(parent, name), cancellation));

    public Task<TemplateResult<TrackTemplateEntry>> SaveAsync(SaveTrackTemplate request, CancellationToken cancellation) =>
        Try(async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            long generation = request.ProjectGeneration ?? ProjectGeneration;
            if (generation != ProjectGeneration) throw new StaleTemplateException();
            var (document, metadata) = TemplateCapture.Capture(target, request, projectDirectory?.Invoke(),
                LibraryDirectory, customDevices?.Invoke());
            var revision = Guid.NewGuid();
            string directory = _library.DirectoryFor(revision);
            bool committed = false;
            try
            {
                await TemplateMedia.Write(target, document, directory, generation, cancellation);
                await Task.Run(() =>
                {
                    ProjectService.SaveManifestAndState(document, directory);
                    foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                        metadata.Digests.Add(Path.GetRelativePath(directory, path).Replace('\\', '/'), TemplateMedia.Digest(path));
                    foreach (var (key, path) in metadata.References)
                        metadata.Digests.Add(key, TemplateMedia.Digest(path));
                    File.WriteAllBytes(Path.Combine(directory, Metadata), JsonSerializer.SerializeToUtf8Bytes(metadata));
                    TemplateValidation.Validate(ProjectService.Load(directory), metadata);
                    cancellation.ThrowIfCancellationRequested();
                }, cancellation);
                var entry = await LibraryWork(() => _library.Commit(request, revision,
                    () => generation == ProjectGeneration), cancellation);
                committed = true;
                return entry;
            }
            finally
            {
                if (!committed && Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        });

    public Task<TemplateResult<TemplateInsertion>> InsertAsync(TemplateRevision key, TemplatePlacement placement,
        CancellationToken cancellation, Func<IReadOnlyList<string>, Task<bool>>? confirmMissing = null) => Try(async () =>
    {
        long generation = target.Tracks.ProjectGeneration;
        ulong revision = target.Tracks.GraphRevision;
        void CheckDestination()
        {
            if (generation != target.Tracks.ProjectGeneration || revision != target.Tracks.GraphRevision)
                throw new StaleTemplateException();
        }
        var directory = await Task.Run(() => _library.Locate(key), cancellation);
        var (document, metadata, missing, resources) = await LibraryWork(() => Read(key, directory), cancellation);
        if (missing.Count > 0)
        {
            var paths = missing.Select(k => metadata.References[k]).Distinct().Order().ToArray();
            if (confirmMissing is null) throw new FileNotFoundException(paths[0], paths[0]);
            cancellation.ThrowIfCancellationRequested();
            CheckDestination();
            if (!await confirmMissing(paths)) throw new OperationCanceledException();
            // The catalogue or media may have changed while the dialog was open.
            (document, metadata, missing, resources) = await LibraryWork(() => Read(key, directory), cancellation);
            if (missing.Any(k => !paths.Contains(metadata.References[k]))) throw new StaleTemplateException();
            TemplateMedia.OmitMissing(document, missing);
        }
        cancellation.ThrowIfCancellationRequested();
        using var lease = await LibraryWork(_library.AcquireReader, cancellation);
        cancellation.ThrowIfCancellationRequested();
        CheckDestination();
        if (_library.Locate(key) != directory) throw new StaleTemplateException();
        return TemplateRestore.Insert(target, document, metadata, directory, placement,
            customDevices?.Invoke(), resources);
    });

    private (ProjectDocument, TemplateDocument, HashSet<string>, CustomDeviceSources?) Read(TemplateRevision key, string directory)
    {
        using var lease = _library.AcquireReader();
        var metadata = JsonSerializer.Deserialize<TemplateDocument>(File.ReadAllBytes(Path.Combine(directory, Metadata)))
            ?? throw new InvalidDataException();
        if (metadata.Version != 1) throw new InvalidDataException();
        foreach (var (name, path) in metadata.References)
            if (!Path.IsPathFullyQualified(path) || name == ProjectService.ManifestName || !metadata.Digests.ContainsKey(name))
                throw new InvalidDataException(path);
        var missing = TemplateMedia.Verify(directory, metadata);
        var doc = ProjectService.Load(directory);
        TemplateValidation.Validate(doc, metadata);
        if (!_library.Read().Entries.Any(e => e.Key == key)) throw new StaleTemplateException();
        CustomDeviceSources? resources = null;
        if (doc.Scripting is { } scripting)
        {
            var scripts = ProjectStore.ReadCustomDevices(doc, directory);
            var samples = ProjectStore.ReadCustomSamples(doc, directory);
            if (scripts.Count != (scripting.Devices?.Count ?? 0) || samples.Count != (scripting.Samples?.Count ?? 0))
                throw new InvalidDataException(ProjectService.ManifestName);
            resources = new(scripts, samples);
        }
        return (doc, metadata, missing, resources);
    }
}
