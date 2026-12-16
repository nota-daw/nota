// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NativeCustomError
{
    internal int Code;
    internal int CodeOffset;
    internal fixed byte Message[256];
}

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_custom_intrinsics_json")]
    internal static unsafe partial int CustomIntrinsicsJson(EngineHandle engine, int kind, byte* output, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_program_load")]
    internal static unsafe partial IntPtr CustomProgramLoad(EngineHandle engine, byte* bytes, int length, out NativeCustomError error);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_program_free")]
    internal static partial void CustomProgramFree(IntPtr program);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_set")]
    internal static partial EngineResult CustomSet(EngineHandle engine, int trackId, int chain, int deviceIndex, IntPtr program, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_buffer_set")]
    internal static unsafe partial EngineResult CustomBufferSet(EngineHandle engine, int trackId, int chain, int deviceIndex,
        int bufferId, float* interleaved, int frames, int channels, double sampleRate, byte* fingerprint32);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_buffer_fingerprint")]
    internal static unsafe partial int CustomBufferFingerprint(EngineHandle engine, int trackId, int chain, int deviceIndex,
        int bufferId, int which, byte* output32);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_fault")]
    internal static partial int CustomFault(EngineHandle engine, int trackId, int chain, int deviceIndex, out double atBeat, out float overrunMs, out int codeOffset);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_clear_fault")]
    internal static partial void CustomClearFault(EngineHandle engine, int trackId, int chain, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_set_trusted")]
    internal static partial void CustomSetTrusted(EngineHandle engine, int trackId, int chain, int deviceIndex, int trusted);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_tap_read")]
    internal static unsafe partial int CustomTapRead(EngineHandle engine, int trackId, int chain, int deviceIndex, int tapId, float* output, int maxCount);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_load")]
    internal static partial float CustomLoad(EngineHandle engine, int trackId, int chain, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_fingerprint")]
    internal static unsafe partial int CustomFingerprint(EngineHandle engine, int trackId, int chain, int deviceIndex, int which, byte* output32);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_param_display")]
    internal static partial int CustomParamDisplay(EngineHandle engine, int trackId, int chain, int deviceIndex, int slot, out double value);

    [LibraryImport(Library, EntryPoint = "nota_engine_custom_self_test")]
    internal static unsafe partial int CustomSelfTest(byte* output, int capacity);
}
