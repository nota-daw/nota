// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.App;

/// <summary>Stable ids for the gamepad d-pad (resolved from a hatswitch). All other
/// buttons carry their raw HID usage (1..N); the label a user sees is cosmetic and
/// lives in the mapping UI.</summary>
public enum GamepadButton
{
    DpadUp = -1000,
    DpadDown = -1001,
    DpadLeft = -1002,
    DpadRight = -1003,
}

/// <summary>The pad's continuous controls, in the order
/// the gamepad input API writes them. Values are 0..127: a stick
/// axis is bipolar and rests at 64, trigger travel is unipolar and rests at 0. The
/// triggers also fire L2/R2 button edges — the edge plays a note, the travel drives a
/// mapped parameter.</summary>
public enum GamepadAxis
{
    LeftX = 0, LeftY = 1, RightX = 2, RightY = 3, LeftTrigger = 4, RightTrigger = 5,
    Count = 6,
}
