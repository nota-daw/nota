// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Custom devices (specs/127 step 4) as the engine reports them: why a program was refused,
// and the fault a running device is in (contracts/c-abi.md).

namespace Nota.Application;

/// <summary>The engine refused a device program: its verifier's code, the instruction it is
/// about (-1 when none) and a sentence for the user.</summary>
public sealed record CustomProgramError(int Code, int CodeOffset, string Message);

public enum CustomFaultState
{
    Running = 0,
    NonFinite = 1,
    Dropout = 2,
    Untrusted = 3,
    NoProgram = 4,
    Overrun = 5,
    NotCustom = -1,
}

/// <summary>A custom device's state: what stopped it, at which beat, by how much it overran
/// (a dropout) and where in its program (an over-run).</summary>
public readonly record struct CustomFault(CustomFaultState State, double AtBeat, float OverrunMs, int CodeOffset)
{
    public bool Stopped => State is CustomFaultState.NonFinite or CustomFaultState.Dropout or CustomFaultState.Overrun;
}
