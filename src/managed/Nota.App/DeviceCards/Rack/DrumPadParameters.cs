// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.App;

internal static class DrumPadParameters
{
    internal static readonly string[] Names = { "Volume", "Pan", "Tune", "Decay" };
    internal static readonly float[] Minimum = { 0f, -1f, -48f, 0f };
    internal static readonly float[] Maximum = { 2f, 1f, 48f, 1f };
}
