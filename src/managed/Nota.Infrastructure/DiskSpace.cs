// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

/// <summary>Free space where a download is about to be written.</summary>
internal static class DiskSpace
{
    /// <summary>Free bytes on the volume holding <paramref name="path"/>, which need not exist yet.
    /// Null when it can't be told.</summary>
    public static long? FreeBytes(string path)
        => FreeBytes(path, dir => new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(dir)! : dir).AvailableFreeSpace);

    /// <summary>Asks <paramref name="available"/> about the nearest existing folder, not the root of
    /// the path: on Linux "/" is often another volume than the home folder, and on image-based
    /// systems it is read-only with nothing free (#1478). The system follows symlinks itself.</summary>
    internal static long? FreeBytes(string path, Func<string, long> available)
    {
        try
        {
            string? dir = Path.GetFullPath(path);
            while (dir is not null && !Directory.Exists(dir)) dir = Path.GetDirectoryName(dir);
            return dir is null ? null : available(dir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
