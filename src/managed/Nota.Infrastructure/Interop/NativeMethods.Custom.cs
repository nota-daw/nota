// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>Custom devices (specs/127 step 4): device programs verified and run by the engine.</summary>
/// <remarks>Part of <see cref="NotaEngine"/>'s P/Invoke surface; see nota_engine.h.</remarks>
internal static partial class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NotaCustomError
    {
        public int Code;
        public int CodeOffset;
        public fixed byte Message[256];
    }

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_intrinsics_json")]
    internal static partial int CustomIntrinsicsJson(IntPtr engine, int kind, byte[]? output, int capacity);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_program_load")]
    internal static unsafe partial IntPtr CustomProgramLoad(IntPtr engine, byte[] bytes, int length, NotaCustomError* error);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_program_free")]
    internal static partial void CustomProgramFree(IntPtr program);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_set")]
    internal static partial NotaResult CustomSet(IntPtr engine, int trackId, int chain, int deviceIndex, IntPtr program, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_fault")]
    internal static partial int CustomFault(IntPtr engine, int trackId, int chain, int deviceIndex,
        out double atBeat, out float overrunMs, out int codeOffset);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_clear_fault")]
    internal static partial void CustomClearFault(IntPtr engine, int trackId, int chain, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_set_trusted")]
    internal static partial void CustomSetTrusted(IntPtr engine, int trackId, int chain, int deviceIndex, int trusted);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_tap_read")]
    internal static partial int CustomTapRead(IntPtr engine, int trackId, int chain, int deviceIndex, int tap,
        [Out] float[] output, int max);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_load")]
    internal static partial float CustomLoad(IntPtr engine, int trackId, int chain, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_fingerprint")]
    internal static partial int CustomFingerprint(IntPtr engine, int trackId, int chain, int deviceIndex, int which, [Out] byte[] out32);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_param_display")]
    internal static partial int CustomParamDisplay(IntPtr engine, int trackId, int chain, int deviceIndex, int slot,
        out double value);

    [LibraryImport(Lib, EntryPoint = "nota_engine_custom_self_test")]
    internal static partial int CustomSelfTest([Out] byte[] output, int capacity);
}
