// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

/// <summary>Checked main-audio routing authoring result, mirrored by NotaMainOutputResult.</summary>
public enum MainOutputResult
{
    Ok,
    InvalidSource,
    InvalidDestination,
    IncompatibleDestination,
    Cycle,
}
