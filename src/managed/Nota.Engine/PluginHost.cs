// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Process-wide native plug-in host and scanner catalog.</summary>
public static class PluginHost
{
    public static int Count => NativeMethods.PluginHostPluginCount();
    public static int FailedScanCount => NativeMethods.PluginHostScanFailedCount();

    /// <summary>Service plug-in host events on the host's UI thread.</summary>
    public static int Pump() => NativeMethods.PluginHostPump();

    /// <summary>Scan through the matching native scanner worker. This call blocks.</summary>
    public static int Scan(string workerPath, string? directory = null, bool retryFailed = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(workerPath);
        int result = ScanNative(workerPath, directory, retryFailed);
        return result >= 0 ? result : throw new InvalidOperationException($"Plugin scan failed (code {result}).");
    }

    public static PluginScanProgress? GetScanProgress() =>
        NativeMethods.PluginHostScanProgress(out int done, out int total) == 0 ? null
            : new PluginScanProgress(done, total, Utf8(NativeMethods.PluginHostScanCurrent()) ?? "");

    public static int FindIndex(string id) => NativeMethods.PluginHostIndexOfId(id);
    public static string? GetId(int index) => Utf8(NativeMethods.PluginHostPluginId(index));
    public static string? GetDescription(int index) => Utf8(NativeMethods.PluginHostPluginDesc(index));

    public static PluginEntry? GetEntry(int index)
    {
        if (NativeMethods.PluginHostPluginEntry(index, out var value) != EngineResult.Ok ||
            Utf8(value.Identifier) is not { Length: > 0 } id)
            return null;
        return new PluginEntry(index, id, Utf8(value.Name) ?? "", Utf8(value.Format) ?? "", Utf8(value.Vendor) ?? "",
            Utf8(value.Category) ?? "", value.IsInstrument != 0);
    }

    public static IReadOnlyList<PluginFormat> GetFormats()
    {
        int count = NativeMethods.PluginHostFormatCount();
        var formats = new List<PluginFormat>(Math.Max(count, 0));
        for (int i = 0; i < count; i++)
        {
            if (Utf8(NativeMethods.PluginHostFormatId(i)) is not { Length: > 0 } id) continue;
            string name = Utf8(NativeMethods.PluginHostFormatDisplayName(id)) ?? id;
            bool fileBased = NativeMethods.PluginHostFormatIsFileBased(id) != 0;
            formats.Add(new PluginFormat(id, name, fileBased));
        }
        return formats;
    }

    public static int GetScanPathCount() => NativeMethods.PluginHostScanPathCount();
    public static string? GetScanPath(int index) => Utf8(NativeMethods.PluginHostScanPath(index));
    public static int GetScanPathCount(string format) => NativeMethods.PluginHostScanPathCountFor(format);
    public static string? GetScanPath(string format, int index) => Utf8(NativeMethods.PluginHostScanPathFor(format, index));
    public static int GetDefaultScanPathCount(string format) => NativeMethods.PluginHostDefaultScanPathCount(format);
    public static string? GetDefaultScanPath(string format, int index) => Utf8(NativeMethods.PluginHostDefaultScanPath(format, index));
    public static int RestoreDefaultScanPaths(string format) => NativeMethods.PluginHostRestoreDefaultScanPaths(format);
    public static bool IsScanPathRemoved(string directory) => NativeMethods.PluginHostIsScanPathRemoved(directory) != 0;
    public static bool IsScanPathRemoved(string format, string directory) => NativeMethods.PluginHostIsScanPathRemovedFor(format, directory) != 0;

    public static void AddScanPath(string directory) => EngineException.Check(
        NativeMethods.PluginHostAddScanPath(directory), nameof(AddScanPath));

    public static void AddScanPath(string format, string directory) => EngineException.Check(
        NativeMethods.PluginHostAddScanPathFor(format, directory), nameof(AddScanPath));

    public static void RemoveScanPath(int index) => EngineException.Check(
        NativeMethods.PluginHostRemoveScanPath(index), nameof(RemoveScanPath));

    public static void RemoveScanPath(string format, int index) => EngineException.Check(
        NativeMethods.PluginHostRemoveScanPathFor(format, index), nameof(RemoveScanPath));

    public static void SetAutoloadScope(bool enabled) => NativeMethods.PluginHostAutoloadScope(enabled ? 1 : 0);
    public static string TakeFrozenPluginNotice() => Utf8(NativeMethods.PluginHostFrozenNotice()) ?? "";
    public static void SetPathRoot(string name, string path) => NativeMethods.PathRootSet(name, path ?? "");

    public static void SetEditorTypingKeys(int[] tokenChars)
    {
        ArgumentNullException.ThrowIfNull(tokenChars);
        NativeMethods.EditorKeysSetClaimed(tokenChars, tokenChars.Length);
    }

    public static void PushEditorKey(int code, bool down) => NativeMethods.EditorKeysPush(code, down ? 1 : 0);

    public static int DrainEditorKeys(int[] tokenChars, byte[] down)
    {
        ArgumentNullException.ThrowIfNull(tokenChars);
        ArgumentNullException.ThrowIfNull(down);
        return NativeMethods.EditorKeysDrain(tokenChars, down, Math.Min(tokenChars.Length, down.Length));
    }

    public static float[][] SpectrumAnalyzeOffline(float[] mono, double sampleRate, int hop, double dt, int maxFrames)
    {
        ArgumentNullException.ThrowIfNull(mono);
        const int points = 256;
        var flat = new float[maxFrames * points];
        int count = NativeMethods.SpectrumAnalyzeOffline(mono, mono.Length, sampleRate, hop, dt, flat, maxFrames);
        int valid = Math.Max(0, count);
        var frames = new float[valid][];
        for (int i = 0; i < valid; i++)
            frames[i] = flat.AsSpan(i * points, points).ToArray();
        return frames;
    }

    internal static bool RunFxSelfTest() => NativeMethods.FxSelfTest() != 0;
    internal static bool RunPdcSelfTest() => NativeMethods.PdcSelfTest() != 0;
    internal static int RunPluginEditorSleepSelfTest(int catalogIndex) => NativeMethods.PluginEditorSleepSelfTest(catalogIndex);

    internal static int ScanNative(string workerPath, string? directory, bool retryFailed) => directory is null && !retryFailed
        ? NativeMethods.PluginHostScan(workerPath) : NativeMethods.PluginHostScanEx(workerPath, directory, retryFailed ? 1 : 0);

    private static string? Utf8(IntPtr value) => Marshal.PtrToStringUTF8(value);
}

public readonly record struct PluginScanProgress(int Done, int Total, string Current);
public readonly record struct PluginFormat(string Id, string DisplayName, bool IsFileBased);
public sealed record PluginEntry(int Index, string Id, string Name, string Format, string Vendor, string Category, bool IsInstrument);
