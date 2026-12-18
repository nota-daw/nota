// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Engine;

/// <summary>Sample count per channel and live position in the two-cycle window.</summary>
public readonly record struct StereoLfoPreview(int Count, float Phase);
