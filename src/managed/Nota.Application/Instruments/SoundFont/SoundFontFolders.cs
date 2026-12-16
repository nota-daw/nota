// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Editing the SoundFont folders list (specs/134 US4), as Preferences → Plug-ins does it. The
// settings keep the list; an empty list means the default folder alone, so removing the last
// folder brings the default back rather than leaving nothing to scan.

namespace Nota.Application.SoundFont;

public static class SoundFontFolders
{
    private static StringComparer Paths => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>The folders scanned: <paramref name="saved"/>, or the default folder when it is empty.</summary>
    public static IReadOnlyList<string> Effective(IReadOnlyList<string> saved, string defaultFolder)
        => saved.Count > 0 ? saved.ToList() : [defaultFolder];

    /// <summary>Adds <paramref name="path"/> (once); false when it was already listed.</summary>
    public static bool Add(List<string> saved, string defaultFolder, string path)
    {
        var now = Effective(saved, defaultFolder);
        string clean = path.TrimEnd('/', '\\');
        if (clean.Length == 0 || now.Any(f => Paths.Equals(f.TrimEnd('/', '\\'), clean))) return false;
        saved.Clear();
        saved.AddRange(now);
        saved.Add(clean);
        return true;
    }

    /// <summary>Removes the folder at <paramref name="index"/> of the effective list.</summary>
    public static bool Remove(List<string> saved, string defaultFolder, int index)
    {
        var now = Effective(saved, defaultFolder).ToList();
        if (index < 0 || index >= now.Count) return false;
        now.RemoveAt(index);
        saved.Clear();
        saved.AddRange(now);
        return true;
    }

    /// <summary>Back to the default folder alone.</summary>
    public static void RestoreDefaults(List<string> saved) => saved.Clear();

    public static bool IsDefault(string path, string defaultFolder) => Paths.Equals(path.TrimEnd('/', '\\'), defaultFolder.TrimEnd('/', '\\'));

    /// <summary>Whether the folder exists and its contents can be listed.</summary>
    public static bool IsReadable(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return false;
            using var e = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            e.MoveNext();
            return true;
        }
        catch (Exception) { return false; }
    }
}
