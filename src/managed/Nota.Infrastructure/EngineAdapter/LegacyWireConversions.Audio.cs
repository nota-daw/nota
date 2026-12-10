// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using Nota.Engine.Interop;

namespace Nota.Infrastructure;

internal static partial class LegacyWireConversions
{
    internal static unsafe EngineResult MidiSetClaims(EngineHandle engine, MidiClaim* claims, int count)
    {
        fixed (NativeMidiClaim* nativeClaims = AsWireSpan<MidiClaim, NativeMidiClaim>(new Span<MidiClaim>(claims, count)))
        {
            return EngineNativeMethods.MidiSetClaims(engine, nativeClaims, count);
        }
    }
}
