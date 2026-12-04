// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Remembers that a start with custom graphics settings has not yet drawn its first frame
// (spec 121, FR-015, research R8). Main writes the marker before the UI framework starts; the
// splash's first frame deletes it. If the next start still finds it, that choice crashed, hung or
// left a blank window, so the start falls back to Automatic and tells the user. A plain file in the
// data folder catches crashes, killed hangs and driver failures alike, with no watchdog process.
// Best-effort throughout: nothing here may stop Nota starting.

using System;
using System.IO;
using System.Text.Json;

namespace Nota.Application.Graphics;

/// <summary>The stored graphics values a start tried, as settings.json spells them.</summary>
public sealed record GraphicsValues(string Rendering, string Card, string Presentation);

public static class GraphicsStartMarker
{
    public const string FileName = "graphics-start.pending";

    public static void Write(string dir, GraphicsValues values)
    {
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, FileName), JsonSerializer.Serialize(values));
        }
        catch { /* best-effort: without the marker there is just no recovery for this start */ }
    }

    /// <summary>Reads and removes the marker. False when there is none. An unreadable marker still
    /// counts as a failed start (its values are then empty) and is removed too.</summary>
    public static bool TryTake(string dir, out GraphicsValues values)
    {
        values = new GraphicsValues("", "", "");
        var path = Path.Combine(dir, FileName);
        try
        {
            if (!File.Exists(path)) return false;
        }
        catch { return false; }

        try
        {
            var read = JsonSerializer.Deserialize<GraphicsValues>(File.ReadAllText(path));
            if (read is not null) values = new GraphicsValues(read.Rendering ?? "", read.Card ?? "", read.Presentation ?? "");
        }
        catch { /* unreadable: a failed start with unknown values */ }
        Clear(dir);
        return true;
    }

    public static void Clear(string dir)
    {
        try { File.Delete(Path.Combine(dir, FileName)); }
        catch { /* best-effort */ }
    }
}
