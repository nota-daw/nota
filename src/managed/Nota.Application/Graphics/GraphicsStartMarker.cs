// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Remembers that a start with custom graphics settings has not yet drawn its first frame
// (spec 121, FR-015, research R8). Main writes the marker before the UI framework starts; the
// splash's first frame deletes it. If the next start still finds it, that choice crashed, hung or
// left a blank window, so the start falls back to Automatic and tells the user. A plain file in the
// data folder catches crashes, killed hangs and driver failures alike, with no watchdog process.
//
// The marker names the process that wrote it (id and start time, so a reused id doesn't count).
// Only that process clears it: a safe-mode run or a second copy of Nota never erases another
// start's evidence. And a marker whose process is still running is not a failed start — a second
// copy launched while the first is still opening leaves it alone. Best-effort throughout: nothing
// here may stop Nota starting.

using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Nota.Application.Graphics;

/// <summary>The stored graphics values a start tried, as settings.json spells them.</summary>
public sealed record GraphicsValues(string Rendering, string Card, string Presentation);

/// <summary>The process that wrote a marker: its id and start time (UTC ticks).</summary>
public sealed record GraphicsMarkerOwner(int Pid, long StartTicks)
{
    /// <summary>This process.</summary>
    public static GraphicsMarkerOwner Self()
    {
        long ticks = 0;
        try { using var p = Process.GetCurrentProcess(); ticks = p.StartTime.ToUniversalTime().Ticks; }
        catch { /* start time unknown: the id alone */ }
        return new GraphicsMarkerOwner(Environment.ProcessId, ticks);
    }

    /// <summary>Whether this process is still running. Unknown (no access to it) counts as running,
    /// so a doubtful marker is left for its owner rather than taken as a failure.</summary>
    public bool IsRunning()
    {
        if (Pid <= 0) return false;
        try
        {
            using var p = Process.GetProcessById(Pid);
            if (p.HasExited) return false;
            if (StartTicks == 0) return true;
            try { return Math.Abs(p.StartTime.ToUniversalTime().Ticks - StartTicks) < TimeSpan.TicksPerSecond; }
            catch { return true; }
        }
        catch (ArgumentException) { return false; }   // no process with this id
        catch { return true; }
    }
}

public static class GraphicsStartMarker
{
    public const string FileName = "graphics-start.pending";

    // On disk: the values plus the owner. An older marker without an owner reads as Pid 0 (gone).
    private sealed record MarkerFile(string? Rendering, string? Card, string? Presentation, int Pid, long StartTicks);

    public static void Write(string dir, GraphicsValues values) => Write(dir, values, GraphicsMarkerOwner.Self());

    public static void Write(string dir, GraphicsValues values, GraphicsMarkerOwner owner)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var file = new MarkerFile(values.Rendering, values.Card, values.Presentation, owner.Pid, owner.StartTicks);
            File.WriteAllText(Path.Combine(dir, FileName), JsonSerializer.Serialize(file));
        }
        catch { /* best-effort: without the marker there is just no recovery for this start */ }
    }

    /// <summary>Reads and removes the marker of a start that never drew. False when there is none,
    /// or when its process is still running (another copy of Nota still opening). An unreadable
    /// marker still counts as a failed start (its values are then empty) and is removed too.</summary>
    public static bool TryTake(string dir, out GraphicsValues values) =>
        TryTake(dir, out values, owner => owner.IsRunning());

    public static bool TryTake(string dir, out GraphicsValues values, Func<GraphicsMarkerOwner, bool> isRunning)
    {
        values = new GraphicsValues("", "", "");
        var path = Path.Combine(dir, FileName);
        try
        {
            if (!File.Exists(path)) return false;
        }
        catch { return false; }

        if (Read(path) is { } read)
        {
            if (isRunning(new GraphicsMarkerOwner(read.Pid, read.StartTicks))) return false;
            values = new GraphicsValues(read.Rendering ?? "", read.Card ?? "", read.Presentation ?? "");
        }
        Delete(path);
        return true;
    }

    /// <summary>Removes the marker only if <paramref name="owner"/> wrote it: the first frame of
    /// the start that wrote it. Anyone else's marker, or an unreadable one, stays.</summary>
    public static void ClearIfOwnedBy(string dir, GraphicsMarkerOwner owner)
    {
        var path = Path.Combine(dir, FileName);
        if (Read(path) is { } read && read.Pid == owner.Pid && read.StartTicks == owner.StartTicks) Delete(path);
    }

    private static MarkerFile? Read(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<MarkerFile>(File.ReadAllText(path)) : null; }
        catch { return null; }
    }

    private static void Delete(string path)
    {
        try { File.Delete(path); }
        catch { /* best-effort */ }
    }
}
