// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_gamepad_start")]
    internal static partial void GamepadStart(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_gamepad_stop")]
    internal static partial void GamepadStop(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_gamepad_count")]
    internal static partial int GamepadCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_gamepad_uid")]
    internal static partial IntPtr GamepadUid(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_gamepad_name")]
    internal static partial IntPtr GamepadName(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_gamepad_axis_values")]
    internal static partial int GamepadAxisValues(EngineHandle engine, int pad, [Out] int[] buf, int max);

    [LibraryImport(Library, EntryPoint = "nota_gamepad_poll_events")]
    internal static unsafe partial int GamepadPollEvents(EngineHandle engine, NativeGamepadButtonEvent* buf, int max);
}
