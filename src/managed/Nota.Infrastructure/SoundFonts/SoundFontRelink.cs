// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A SoundFont instrument names its file by path (specs/134, research R12). When a project opens
// on another machine, or after the file moved, the path no longer exists: look the file up by
// name in the SoundFont folders and play that one instead, saying so. Nothing found: the state
// is kept as saved, the card says "File not found" and offers Locate….

using System.IO;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.SoundFont;

namespace Nota.Infrastructure.SoundFonts;

public static class SoundFontRelink
{
    /// <summary>The state to apply: <paramref name="blob"/> as saved, or naming the same-named file
    /// found in <paramref name="library"/> when the saved path is gone (a warning is added).</summary>
    public static byte[] Resolve(byte[] blob, ISoundFontLibrary? library, Action<string> warn)
    {
        if (library is null || SoundFontState.Decode(blob) is not { Path.Length: > 0 } state || File.Exists(state.Path))
            return blob;
        if (library.FindByName(Path.GetFileName(state.Path)) is not { } found) return blob;
        warn(Loc.F("soundfont.relinked", Path.GetFileName(state.Path), found.Folder));
        return (state with { Path = found.Path }).Encode();
    }
}
