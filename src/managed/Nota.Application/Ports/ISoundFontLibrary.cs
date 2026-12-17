// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.SoundFont;

namespace Nota.Application;

/// <summary>One .sf2 or .sfz file found in the SoundFont folders (specs/134, 138): the browser offers
/// each playable one as an entry of its own, named <see cref="DisplayName"/>, that opens in Nota Mosaic.</summary>
public sealed record SoundFontEntry(string Path, string DisplayName, string Folder, long Size, DateTime Modified,
    string BankName, IReadOnlyList<Sf2Preset> Presets, Sf2Status Status)
{
    /// <summary>An SFZ program (text) rather than an SF2 bank.</summary>
    public bool IsSfz => IsSfzPath(Path);

    public static bool IsSfzPath(string path) => path.EndsWith(".sfz", StringComparison.OrdinalIgnoreCase);
}

/// <summary>The SoundFont files in the user's SoundFont folders (Settings.SoundFontFolders).</summary>
public interface ISoundFontLibrary
{
    /// <summary>Every file the last scan found, playable or not, sorted by name.</summary>
    IReadOnlyList<SoundFontEntry> Entries { get; }

    /// <summary>The folders scanned: the settings' list, or the default folder when it is empty.</summary>
    IReadOnlyList<string> Folders { get; }

    /// <summary>The default folder, used when the settings list none.</summary>
    string DefaultFolder { get; }

    /// <summary>Fired (on a worker thread) after a scan changed <see cref="Entries"/>.</summary>
    event Action? Changed;

    /// <summary>Rescans the folders, reusing what the index knows about files that haven't changed.</summary>
    Task ScanAsync(CancellationToken ct = default);

    /// <summary>A file by name — how a project whose SoundFont moved finds it again.</summary>
    SoundFontEntry? FindByName(string fileName, long? size = null);
}
