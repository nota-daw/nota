// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Generation;

/// <summary>A model that makes audio. Its size, license and installed state are the
/// <see cref="IModelStore"/>'s; this is what the choice and the panel need besides.</summary>
/// <param name="TermsVersion">The version of the terms the user has to accept before the
/// download; null for an open license.</param>
/// <param name="Languages">ISO codes it can sing in.</param>
public sealed record GeneratorModel(string Id, string Name, string About, string Needs, string? TermsVersion, IReadOnlyList<string> Languages);

public enum GenerationStep { Loading, Composing, Making, Separating, Fitting }

/// <summary>Where a generation is: the step, the piece of <see cref="Count"/> it works on (from 1;
/// 0 when the step isn't per piece) and the whole run's fraction.</summary>
public readonly record struct GenerationProgress(GenerationStep Step, int Piece, int Count, double Fraction);

public enum GenerationFailure { NoModel, NoVoiceModel, OutOfMemory, DiskFull, Stopped, NoAudio }

/// <summary>A generation that could not finish, with a message for the user (what happened and what to do).</summary>
public sealed class GenerationException(GenerationFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    public GenerationFailure Failure { get; } = failure;
}

/// <summary>Makes loops, melodies and vocals on this computer (specs/152). One at a time.</summary>
public interface IAudioGenerator
{
    IReadOnlyList<GeneratorModel> Models { get; }

    /// <summary>The steps a run with this model goes through, in order.</summary>
    IReadOnlyList<GenerationStep> StepsOf(string model, bool voiceOnly);

    /// <summary>The full text of the model's terms, or null when it has none.</summary>
    string? TermsOf(string model);

    /// <summary>What this computer brings for it ("GeForce RTX 3060, 12 GB"), when that is known.</summary>
    string? Computer { get; }

    bool Busy { get; }

    /// <summary>Makes, fits and saves the variations; nothing in the project changes. Throws
    /// <see cref="GenerationException"/> or <see cref="OperationCanceledException"/>, and leaves
    /// no files then.</summary>
    Task<IReadOnlyList<GeneratedAudio>> GenerateAsync(string model, GenerationRequest request,
        IProgress<GenerationProgress>? progress = null, CancellationToken ct = default);
}

/// <summary>Makes the copy of a result that is played in the panel: the preview player plays a file
/// as it is, so tempo and shift have to be in the file.</summary>
public interface IAuditionCopies
{
    /// <summary>A file with <paramref name="audio"/> at <paramref name="bpm"/>, its shift applied;
    /// the file itself when it already sounds like that.</summary>
    Task<string> CopyAsync(GeneratedAudio audio, double bpm, CancellationToken ct = default);
}

/// <summary>Which model is in use, and whether its terms were accepted. Shared by the panel,
/// Settings and the assistant tools, so all three agree.</summary>
public sealed class GeneratorChoice(ISettingsService settings, IModelStore store, IAudioGenerator generator)
{
    public string Picked => generator.Models.Any(m => m.Id == settings.Current.GenerateModel)
        ? settings.Current.GenerateModel : generator.Models[0].Id;

    /// <summary>Another model was picked, in the panel or in Settings.</summary>
    public event Action? Changed;

    /// <summary>The picked model if it is installed, otherwise another that is, or null.</summary>
    public string? InUse => store.IsInstalled(Picked) ? Picked
        : generator.Models.FirstOrDefault(m => store.IsInstalled(m.Id))?.Id;

    public GeneratorModel? Find(string? id) => generator.Models.FirstOrDefault(m => m.Id == id);

    public void Pick(string id)
    {
        if (settings.Current.GenerateModel == id) return;
        settings.Current.GenerateModel = id;
        settings.Save();
        Changed?.Invoke();
    }

    /// <summary>When this version of the terms was accepted; null when it has not been.</summary>
    public DateTimeOffset? Accepted(string id)
        => Find(id) is { TermsVersion: { } v } && settings.Current.GenerateTerms.TryGetValue(id, out var a) && a.Version == v ? a.At : null;

    public bool NeedsAcceptance(string id) => Find(id)?.TermsVersion is not null && Accepted(id) is null;

    public void Accept(string id)
    {
        if (Find(id)?.TermsVersion is not { } version) return;
        settings.Current.GenerateTerms[id] = new AcceptedTerms { Version = version, At = DateTimeOffset.Now };
        settings.Save();
    }
}
