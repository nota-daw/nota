// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Draw's chord stamp (specs/125, FR-018, data-model.md § Chord): pitch offsets from the clicked
// pitch. Off places one note.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing.EditTools;

public static class Chords
{
    public const string Off = "off";

    /// <summary>The chord ids in menu order with their offsets in semitones.</summary>
    public static readonly IReadOnlyList<(string Id, int[] Offsets)> All = new (string, int[])[]
    {
        (Off, new[] { 0 }),
        ("major", new[] { 0, 4, 7 }),
        ("minor", new[] { 0, 3, 7 }),
        ("diminished", new[] { 0, 3, 6 }),
        ("augmented", new[] { 0, 4, 8 }),
        ("sus2", new[] { 0, 2, 7 }),
        ("sus4", new[] { 0, 5, 7 }),
        ("major7", new[] { 0, 4, 7, 11 }),
        ("minor7", new[] { 0, 3, 7, 10 }),
        ("dominant7", new[] { 0, 4, 7, 10 }),
    };

    public static bool Known(string? id) => id is not null && All.Any(c => c.Id == id);

    /// <summary>The offsets of <paramref name="id"/>; an unknown id reads as Off.</summary>
    public static int[] Offsets(string? id) => All.FirstOrDefault(c => c.Id == id).Offsets ?? new[] { 0 };

    /// <summary>The chord's pitches from <paramref name="root"/>, dropping any past 0–127.</summary>
    public static IEnumerable<int> Pitches(string? id, int root) => Offsets(id).Select(o => root + o).Where(p => p is >= 0 and <= 127);
}
