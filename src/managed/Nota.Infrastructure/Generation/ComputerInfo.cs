// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

namespace Nota.Infrastructure.Generation;

/// <summary>What the computer brings for a model: "GeForce RTX 3060, 12 GB". Read once.</summary>
internal static class ComputerInfo
{
    private static readonly Lazy<string?> Known = new(() =>
    {
        try { return OperatingSystem.IsWindows() ? Windows() : OperatingSystem.IsMacOS() ? Mac() : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                  or System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    });

    public static string? Description => Known.Value;

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string? Windows()
    {
        (string Name, long Memory) best = ("", 0);
        using var cards = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var id in cards?.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsAsciiDigit)) ?? [])
        {
            using var card = cards!.OpenSubKey(id);
            if (card?.GetValue("DriverDesc") is string name && card.GetValue("HardwareInformation.qwMemorySize") is long memory && memory > best.Memory)
                best = (name, memory);
        }
        return best.Memory > 0 ? Text(best.Name, best.Memory) : null;
    }

    private static string? Mac()
        => Sysctl("machdep.cpu.brand_string") is { Length: > 0 } chip && long.TryParse(Sysctl("hw.memsize"), CultureInfo.InvariantCulture, out long memory)
            ? Text(chip, memory) : null;

    private static string Text(string name, long memory)
        => $"{name.Replace("NVIDIA ", "", StringComparison.Ordinal)}, {Math.Round(memory / (double)(1L << 30)).ToString(CultureInfo.InvariantCulture)}\u2009GB";

    private static string Sysctl(string name)
    {
        var start = new ProcessStartInfo("/usr/sbin/sysctl", ["-n", name]) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(start)!;
        var text = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(2000);
        return text;
    }
}
