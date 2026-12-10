// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using Nota.Engine.Interop;

namespace Nota.Infrastructure;

internal static partial class LegacyWireConversions
{
    internal static unsafe int GamepadPollEvents(EngineHandle engine, GamepadButtonEvent[] buf, int max)
    {
        fixed (NativeGamepadButtonEvent* nativeBuf = AsWireSpan<GamepadButtonEvent, NativeGamepadButtonEvent>(buf))
        {
            return EngineNativeMethods.GamepadPollEvents(engine, nativeBuf, max);
        }
    }
}
