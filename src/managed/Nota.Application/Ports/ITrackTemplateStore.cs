// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

public readonly record struct TemplateRevision(Guid Entry, Guid Revision);
public sealed record TemplateFolder(Guid Id, Guid Parent, string Name);
public sealed record TrackTemplateEntry(TemplateRevision Key, Guid Folder, string Name);
public sealed record TrackTemplateCatalogue(IReadOnlyList<TemplateFolder> Folders,
    IReadOnlyList<TrackTemplateEntry> Entries);

public sealed record SaveTrackTemplate(IReadOnlyList<int> TrackIds, Guid Folder, string Name,
    bool IncludeContent = false, bool CopyMedia = true, TemplateRevision? Replace = null, long? ProjectGeneration = null);

// A header anchors Add track. A drop identifies a gap inside a parent group.
public abstract record TemplatePlacement
{
    public sealed record Append : TemplatePlacement;
    public sealed record Header(int TrackId) : TemplatePlacement;
    public sealed record Gap(int? GroupId, int Index) : TemplatePlacement;
}

public enum TemplateFailure { Cancelled, Stale, Invalid, MissingDependency, Capacity, Storage }
public sealed record TemplateError(TemplateFailure Kind, string? Resource = null);
public sealed record TemplateInsertion(IReadOnlyList<int> TrackIds, IReadOnlyList<string> Warnings);

public abstract record TemplateResult<T>
{
    public sealed record Success(T Value) : TemplateResult<T>;
    public sealed record Failure(TemplateError Error) : TemplateResult<T>;
}

/// <summary>Calls originate on the control thread. Only detached file work may run off-thread.</summary>
public interface ITrackTemplateStore
{
    long ProjectGeneration { get; }
    string LibraryDirectory { get; }
    Task<TemplateResult<string>> LocateFolderAsync(Guid id);
    Task<TemplateResult<bool>> DeleteFolderAsync(Guid id, TrackTemplateCatalogue expected, Func<string, bool> trash);
    Task<TemplateResult<TrackTemplateCatalogue>> ListAsync(CancellationToken cancellation);
    Task<TemplateResult<string>> LocateAsync(TemplateRevision key);
    Task<TemplateResult<bool>> DeleteAsync(TemplateRevision key, Func<string, bool> trash);
    Task<TemplateResult<TemplateFolder>> CreateFolderAsync(Guid parent, string name, CancellationToken cancellation);
    Task<TemplateResult<TrackTemplateEntry>> SaveAsync(SaveTrackTemplate request, CancellationToken cancellation);
    Task<TemplateResult<TemplateInsertion>> InsertAsync(TemplateRevision key, TemplatePlacement placement,
        CancellationToken cancellation, Func<IReadOnlyList<string>, Task<bool>>? confirmMissing = null);
}
