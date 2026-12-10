// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    private const string Library = "nota_engine";

    [LibraryImport(Library, EntryPoint = "nota_engine_create")]
    internal static partial IntPtr Create();

    [LibraryImport(Library, EntryPoint = "nota_engine_destroy")]
    internal static partial void Destroy(IntPtr engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_version")]
    internal static partial IntPtr Version();

    [LibraryImport(Library, EntryPoint = "nota_set_data_dir", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult SetDataDirectory(string path);

    [LibraryImport(Library, EntryPoint = "nota_get_data_dir")]
    internal static partial IntPtr DataDirectory();

    [LibraryImport(Library, EntryPoint = "nota_engine_reset")]
    internal static partial void Reset(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_offline")]
    internal static unsafe partial EngineResult RenderOffline(EngineHandle engine, float* buffer, int frames);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_offline_at")]
    internal static unsafe partial EngineResult RenderOfflineAt(EngineHandle engine, float* buffer, int frames, double sampleRate);
}

internal enum EngineResult
{
    Ok = 0,
    Unknown = 1,
    InvalidArg = 2,
    AudioDevice = 3,
    AlreadyRunning = 4,
    NotRunning = 5,
}
