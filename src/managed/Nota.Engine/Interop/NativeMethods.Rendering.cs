// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_render_device_block")]
    internal static partial EngineResult RenderDeviceBlock(EngineHandle engine, [Out] float[] outBuffer, int frames);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_device_block_cue")]
    internal static partial EngineResult RenderDeviceBlockCue(EngineHandle engine, [Out] float[] mainOut, [Out] float[]? cueOut, int frames);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_threads")]
    internal static partial int RenderThreads(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_threads_cpu_seconds")]
    internal static partial double RenderThreadsCpuSeconds(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_thread_cpu_seconds")]
    internal static partial int AudioThreadCpuSeconds(EngineHandle engine, [Out] double[] seconds, int capacity);
}
